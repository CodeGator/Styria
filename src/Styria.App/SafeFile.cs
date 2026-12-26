namespace Styria.App;

/// <summary>This class writes files safely, so a crash leaves the old file or the new one.</summary>
/// <remarks>A power cut does the same.</remarks>
public static class SafeFile
{
    /// <summary>This method writes a file so that a failure can never leave it half written.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="bytes">What to write.</param>
    /// <remarks>
    /// The bytes go to a new file beside the old one and are flushed to the disk before the new one
    /// takes its name, which the file system does in one step.
    /// </remarks>
    public static void Write(string path, ReadOnlySpan<byte> bytes)
    {
        // A link stays a link: it is what it points to that is replaced.
        var target = File.Exists(path) && File.ResolveLinkTarget(path, returnFinalTarget: true) is { } linked
            ? linked.FullName
            : Path.GetFullPath(path);
        if (File.Exists(target) && new FileInfo(target).IsReadOnly)
            throw new UnauthorizedAccessException($"{Path.GetFileName(target)} is read-only.");

        // A name no file has, so that nothing of anyone's is written over.
        var temporary = $"{target}.{Path.GetRandomFileName()}.saving";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                stream.Write(bytes);
                stream.Flush(flushToDisk: true);
            }

            if (!OperatingSystem.IsWindows() && File.Exists(target))
                File.SetUnixFileMode(temporary, File.GetUnixFileMode(target));
            File.Move(temporary, target, overwrite: true);
        }
        finally
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A file left over does no harm, and mustn't hide why the save failed.
            }
        }
    }
}
