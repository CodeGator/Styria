using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Styria.Model;

namespace Styria.App;

/// <summary>This record holds unsaved work on a form, kept aside in case it is lost.</summary>
/// <param name="Path">The form's XAML file.</param>
/// <param name="Xaml">The unsaved XAML, or null if it had no changes.</param>
/// <param name="Code">The unsaved code-behind, or null if it had no changes.</param>
/// <param name="XamlWas">A hash of the XAML file the changes were made to.</param>
/// <param name="CodeWas">The same for the code-behind.</param>
/// <param name="Process">The designer that wrote it, and when that started.</param>
/// <param name="Time">When the work was kept.</param>
/// <param name="Started">When that designer started.</param>
public sealed record Backup(string Path, byte[]? Xaml, byte[]? Code, string XamlWas, string CodeWas,
    DateTime Time, int Process, long Started)
{
    private const long MaxFileBytes = 4L * XamlDocument.MaxBytes;

    /// <summary>This method makes a fingerprint of some bytes.</summary>
    /// <param name="bytes">The bytes.</param>
    /// <returns>The fingerprint, in hexadecimal.</returns>
    public static string Hash(byte[] bytes) => Convert.ToHexString(SHA256.HashData(bytes));

    /// <summary>This method works out where the backup of a form is kept.</summary>
    /// <param name="folder">The folder the backups are kept in.</param>
    /// <param name="path">The path of the form.</param>
    /// <returns>The path of the backup.</returns>
    /// <remarks>There is one for each file.</remarks>
    public static string FileFor(string folder, string path) => System.IO.Path.Combine(folder,
        Hash(Encoding.UTF8.GetBytes(path.ToUpperInvariant()))[..16] + ".json");

    /// <summary>This method reads a backup from a file.</summary>
    /// <param name="file">The path of the backup.</param>
    /// <returns>The backup in a file, or null if there is none that can be read.</returns>
    public static Backup? Read(string file)
    {
        try
        {
            return File.Exists(file) && new FileInfo(file).Length <= MaxFileBytes
                && JsonSerializer.Deserialize<Backup>(File.ReadAllBytes(file)) is { Path: not null } backup
                ? backup
                : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return null;
        }
    }

    /// <summary>This method writes the backup to a file.</summary>
    /// <param name="file">The path of the file.</param>
    public void Write(string file)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(file)!);
        SafeFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(this));
    }

    /// <summary>This method tells whether another running designer wrote this backup.</summary>
    /// <returns>True if another running designer wrote it; otherwise, false.</returns>
    /// <remarks>If so, it is that designer's business.</remarks>
    public bool IsAnothers()
    {
        if (Process == Environment.ProcessId)
            return false;
        try
        {
            using var other = System.Diagnostics.Process.GetProcessById(Process);
            return other.StartTime.Ticks == Started;
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException
            or System.ComponentModel.Win32Exception)
        {
            return false;
        }
    }
}
