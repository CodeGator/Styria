using Styria.App;

namespace Styria.Tests;

public class DiskFileTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("styria-disk").FullName;

    public void Dispose()
    {
        Directory.Delete(_folder, true);
        GC.SuppressFinalize(this);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(10)]
    [InlineData(32 * 1024)]
    [InlineData(32 * 1024 + 1)]
    [InlineData(300 * 1024)]
    public void A_file_that_is_as_it_was_gives_back_what_was_known(int length)
    {
        var known = Data(length);
        Assert.Same(known, DiskFile.Read(Make(known), known));
    }

    [Theory]
    [InlineData(10, 0)]
    [InlineData(300 * 1024, 150 * 1024)]
    [InlineData(300 * 1024, 300 * 1024 - 1)]
    [InlineData(300 * 1024, 32 * 1024)]
    public void A_file_changed_in_one_place_gives_new_bytes(int length, int where)
    {
        var known = Data(length);
        var now = (byte[])known.Clone();
        now[where] ^= 0xFF;

        var read = DiskFile.Read(Make(now), known);
        Assert.NotSame(known, read);
        Assert.Equal(now, read);
    }

    [Theory]
    [InlineData(100, 50)]
    [InlineData(100, 200)]
    [InlineData(0, 5)]
    [InlineData(5, 0)]
    public void A_file_of_another_length_is_read_whole(int was, int now)
    {
        var read = DiskFile.Read(Make(Data(now, 9)), Data(was));
        Assert.Equal(Data(now, 9), read);
    }

    [Fact]
    public void A_missing_file_is_an_error_as_before() =>
        Assert.ThrowsAny<IOException>(() => DiskFile.Read(Path.Combine(_folder, "none"), []));

    private string Make(byte[] bytes)
    {
        var path = Path.Combine(_folder, "f.bin");
        File.WriteAllBytes(path, bytes);
        return path;
    }

    private static byte[] Data(int length, byte seed = 1) =>
        [.. Enumerable.Range(0, length).Select(i => (byte)(i * 31 + seed))];
}
