using System.Text.Json;

namespace Styria.App;

/// <summary>This class remembers the project folders the user has said may be built and run.</summary>
/// <remarks>
/// Drawing a form loads its project's code and building runs its MSBuild targets, so a folder nobody
/// has vouched for is only ever read as text.
/// </remarks>
public class TrustStore
{
    private const long MaxFileBytes = 1 << 20;
    private readonly string? _file;
    private readonly HashSet<string> _folders = new(OperatingSystem.IsLinux() ? StringComparer.Ordinal : StringComparer.OrdinalIgnoreCase);

    /// <summary>This property gets the user's own list of trusted folders.</summary>
    /// <remarks>Tests put one of theirs here.</remarks>
    public static TrustStore Default { get; set; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Styria", "trusted.json"));

    /// <summary>This constructor opens a list of trusted folders.</summary>
    /// <param name="file">Where the folders are kept between runs, or null to keep them for this run only.</param>
    public TrustStore(string? file)
    {
        _file = file;
        try
        {
            if (file is not null && File.Exists(file) && new FileInfo(file).Length <= MaxFileBytes
                && JsonSerializer.Deserialize<string[]>(File.ReadAllBytes(file)) is { } known)
            {
                foreach (var folder in known)
                    _folders.Add(Normal(folder));
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or ArgumentException or NotSupportedException)
        {
            // A list that can't be read trusts nothing, which is the safe way to be wrong.
            _folders.Clear();
        }
    }

    /// <summary>This method tells whether a folder is trusted.</summary>
    /// <param name="folder">The path of the folder.</param>
    /// <returns>True if the folder is trusted; otherwise, false.</returns>
    public virtual bool IsTrusted(string folder) => _folders.Contains(Normal(folder));

    /// <summary>This method trusts a folder from now on.</summary>
    /// <param name="folder">The path of the folder.</param>
    /// <exception cref="IOException">The list could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The list could not be written.</exception>
    /// <remarks>It stays trusted for this run even if the list can't be written.</remarks>
    public void Trust(string folder)
    {
        if (!_folders.Add(Normal(folder)) || _file is null)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
        SafeFile.Write(_file, JsonSerializer.SerializeToUtf8Bytes(_folders.Order(StringComparer.OrdinalIgnoreCase).ToArray()));
    }

    private static string Normal(string folder) => Path.TrimEndingDirectorySeparator(Path.GetFullPath(folder));
}
