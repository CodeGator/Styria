using System.Diagnostics;
using System.Text;

namespace Styria.Code;

/// <summary>This class starts the user's app from its last build.</summary>
public static class ProjectRun
{
    /// <summary>This method tells whether a project builds a program rather than a library.</summary>
    /// <param name="projectFile">The path of the project file.</param>
    /// <param name="runner">Runs dotnet, or null to run the real one.</param>
    /// <param name="cancel">Cancels the question.</param>
    /// <returns>True if the project builds a program; otherwise, false.</returns>
    public static async Task<bool> CanRunAsync(string projectFile, IDotnetRunner? runner = null,
        CancellationToken cancel = default)
    {
        var result = await (runner ?? DotnetRunner.Default).RunAsync(
            Path.GetDirectoryName(Path.GetFullPath(projectFile))!,
            ["msbuild", Path.GetFileName(projectFile), "-getProperty:OutputType"], DotnetRunner.Query, cancel);
        return result.Succeeded && result.Output.Trim() is "Exe" or "WinExe";
    }

    /// <summary>This method runs a project's app.</summary>
    /// <param name="wrote">Told each line the app writes, from a background thread.</param>
    /// <param name="projectFile">The path of the project file.</param>
    /// <returns>The running process.</returns>
    public static Process Start(string projectFile, Action<string> wrote)
    {
        var process = new Process
        {
            StartInfo = Dotnet(projectFile, "run", "--project", Path.GetFileName(projectFile), "--no-build"),
        };
        DataReceivedEventHandler read = (_, e) =>
        {
            if (!string.IsNullOrWhiteSpace(e.Data))
                wrote(e.Data.Trim());
        };
        process.OutputDataReceived += read;
        process.ErrorDataReceived += read;
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        return process;
    }

    private static ProcessStartInfo Dotnet(string projectFile, params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(Path.GetFullPath(projectFile)),
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);
        return start;
    }
}
