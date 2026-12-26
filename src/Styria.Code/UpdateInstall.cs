using System.Diagnostics;
using System.Runtime.Versioning;
using System.Text.Json;

namespace Styria.Code;

/// <summary>This record is what the helper is told to do.</summary>
/// <param name="Version">The version being installed.</param>
/// <param name="Installer">The path of the installer.</param>
/// <param name="Sha256">What the installer's SHA-256 must still be.</param>
/// <param name="App">The program to start again.</param>
/// <param name="Pid">The running program, which has to close first.</param>
/// <param name="Session">The form that was open, if it was saved to a file; to be opened again.</param>
public sealed record UpdateJob(string Version, string Installer, string Sha256, string App, int Pid, string? Session);

/// <summary>This record is how the installing went, as the helper tells the program it starts.</summary>
/// <param name="Version">The version that was being installed.</param>
/// <param name="Outcome">Installed, RestartNeeded, Cancelled or Failed.</param>
/// <param name="Why">Why it failed, or empty.</param>
/// <param name="Log">The path of the installer's own account of it.</param>
/// <param name="Session">The form that was open, to be opened again.</param>
public sealed record UpdateReport(string Version, string Outcome, string Why, string Log, string? Session);

/// <summary>This class installs a downloaded update.</summary>
/// <remarks>
/// A running program cannot be replaced, so a script in the temporary files (the helper) does it: it waits
/// for Styria to close, runs the installer with only its progress bar, and starts Styria again.
/// </remarks>
public static class UpdateInstall
{
    /// <summary>This constant is the argument Styria is started with afterwards; the report's path follows it.</summary>
    public const string AfterUpdate = "--after-update";

    private const string Helper = "update.ps1";
    private const string Job = "job.json";
    private const string Report = "report.json";
    private const string Log = "install.log";
    private static readonly TimeSpan Stale = TimeSpan.FromHours(24);

    /// <summary>This method tells whether a file in an update's folder is one an update made.</summary>
    /// <param name="name">The file's name.</param>
    /// <returns>True if it is; otherwise, false.</returns>
    internal static bool IsOurs(string name) =>
        name.EndsWith(".msi", StringComparison.OrdinalIgnoreCase) || name is Helper or Job or Report or Log;

    /// <summary>This method tells whether the program running is the installed one, which an installer can replace.</summary>
    /// <returns>True if it is; otherwise, false. A portable or development copy is not.</returns>
    public static bool InstalledHere() =>
        OperatingSystem.IsWindows() && Environment.ProcessPath is { } program && IsInstalled(program, InstallFolder());

    /// <summary>This method tells whether a program is the one the installer put in a folder.</summary>
    /// <param name="program">The path of the running program.</param>
    /// <param name="folder">Where the installer put Styria, or null.</param>
    /// <returns>True if it is; otherwise, false.</returns>
    internal static bool IsInstalled(string program, string? folder)
    {
        if (folder is null || !Path.IsPathFullyQualified(folder))
            return false;
        // Windows takes two paths for the same place whatever the case of the letters, the kind of slash, or a slash at the end.
        static string Plain(string path) => Path.GetFullPath(path).TrimEnd('\\', '/').ToUpperInvariant();
        return Plain(program) == Plain(Path.Combine(folder, Path.GetFileName(program)))
            && Path.GetFileName(program).Equals("Styria.App.exe", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>This method puts the helper beside the downloaded installer, with its job, and starts it.</summary>
    /// <param name="ready">The installer that was downloaded.</param>
    /// <param name="session">The path of the form that is open, or null.</param>
    /// <remarks>The program is to close at once afterwards; the helper waits for it.</remarks>
    public static void Launch(ReadyUpdate ready, string? session)
    {
        var app = Environment.ProcessPath ?? throw new InvalidOperationException("The program's own path is not known.");
        var script = Path.Combine(ready.Folder, Helper);
        using (var stream = typeof(UpdateInstall).Assembly.GetManifestResourceStream("UpdateHelper.ps1")!)
        using (var file = File.Create(script))
            stream.CopyTo(file);
        var job = Path.Combine(ready.Folder, Job);
        File.WriteAllText(job, JsonSerializer.Serialize(
            new UpdateJob(ready.Version.ToString(3), ready.Installer, ready.Sha256, app, Environment.ProcessId, session)));

        var powershell = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.System), "WindowsPowerShell", "v1.0", "powershell.exe");
        var start = new ProcessStartInfo(powershell)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            // Not the update's folder, which could then not be deleted.
            WorkingDirectory = Path.GetTempPath(),
            ArgumentList = { "-NoProfile", "-NonInteractive", "-ExecutionPolicy", "Bypass", "-WindowStyle", "Hidden", "-File", script, "-Job", job },
        };
        Process.Start(start)?.Dispose();
    }

    /// <summary>This method reads the report the helper left.</summary>
    /// <param name="path">The path of the report.</param>
    /// <returns>The report, or null if there is none that can be read.</returns>
    public static UpdateReport? ReadReport(string path)
    {
        try
        {
            if (!File.Exists(path) || new FileInfo(path).Length > 1 << 16)
                return null;
            return JsonSerializer.Deserialize<UpdateReport>(File.ReadAllBytes(path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>This method deletes the folders of updates that were left behind.</summary>
    /// <param name="keep">The folder of the update that has just ended, which is deleted whatever its age; or null.</param>
    public static void Tidy(string? keep = null)
    {
        try
        {
            // Only a folder an update made, so that a made-up argument can't point this anywhere else.
            if (keep is not null && IsUpdateFolder(keep))
                UpdateDownload.Discard(keep);
            foreach (var folder in Directory.EnumerateDirectories(Path.GetTempPath(), UpdateDownload.FolderPrefix + "*"))
            {
                if (DateTime.UtcNow - Directory.GetLastWriteTimeUtc(folder) > Stale)
                    UpdateDownload.Discard(folder);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A later start tries again.
        }
    }

    private static bool IsUpdateFolder(string folder)
    {
        var full = Path.GetFullPath(folder).TrimEnd('\\', '/');
        var temp = Path.GetFullPath(Path.GetTempPath()).TrimEnd('\\', '/');
        return string.Equals(Path.GetDirectoryName(full), temp, StringComparison.OrdinalIgnoreCase)
            && Path.GetFileName(full).StartsWith(UpdateDownload.FolderPrefix, StringComparison.Ordinal);
    }

    // Where the installer last put Styria, which it writes to the registry (installer/styria.wxs).
    [SupportedOSPlatform("windows")]
    private static string? InstallFolder()
    {
        using var key = Microsoft.Win32.RegistryKey.OpenBaseKey(Microsoft.Win32.RegistryHive.LocalMachine, Microsoft.Win32.RegistryView.Registry64)
            .OpenSubKey(@"Software\CodeGator\Styria");
        return key?.GetValue("InstallFolder") as string;
    }
}
