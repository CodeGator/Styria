namespace Styria.App;

/// <summary>This class reads a file that was probably read before and has probably not changed.</summary>
public static class DiskFile
{
    private const int Chunk = 32 * 1024;

    /// <summary>This method reads a file, giving back the bytes already known if it has not changed.</summary>
    /// <param name="path">The path of the file.</param>
    /// <param name="known">The bytes the file was last known to hold.</param>
    /// <returns>The bytes that were read.</returns>
    /// <exception cref="IOException">The file could not be read.</exception>
    /// <exception cref="UnauthorizedAccessException">The file could not be read.</exception>
    /// <remarks>
    /// Looking at an unchanged file allocates nothing that lasts. Reading it all each time would put a
    /// file of any size in the large object heap whenever the window is returned to.
    /// </remarks>
    public static byte[] Read(string path, byte[] known)
    {
        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 1);
        if (stream.Length == known.Length && Same(stream, known))
            return known;
        stream.Position = 0;
        var bytes = new byte[stream.Length];
        stream.ReadExactly(bytes);
        return bytes;
    }

    private static bool Same(FileStream stream, byte[] known)
    {
        var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent(Chunk);
        try
        {
            for (var at = 0; at < known.Length;)
            {
                var read = stream.Read(buffer, 0, Math.Min(Chunk, known.Length - at));
                if (read == 0 || !buffer.AsSpan(0, read).SequenceEqual(known.AsSpan(at, read)))
                    return false;
                at += read;
            }

            return true;
        }
        finally
        {
            System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
        }
    }
}
