using System.Runtime.CompilerServices;
using Styria.App;

namespace Styria.Tests;

internal static class CrashLogElsewhere
{
    /// <summary>What the other tests make fail is not put in the user's own log.</summary>
    [ModuleInitializer]
    internal static void Start() => CrashLog.File = Path.Combine(Path.GetTempPath(), "styria-tests-log", "styria.log");
}

// One at a time: the log's place is shared.
[Collection("CrashLog")]
public class CrashLogTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("styria-log").FullName;
    private readonly string _was = CrashLog.File;

    public CrashLogTests() => CrashLog.File = Path.Combine(_folder, "logs", "styria.log");

    public void Dispose()
    {
        CrashLog.File = _was;
        Directory.Delete(_folder, true);
        GC.SuppressFinalize(this);
    }

    [Fact]
    public void An_entry_keeps_what_happened_and_the_whole_exception()
    {
        Exception? caught = null;
        try
        {
            throw new InvalidOperationException("Boom");
        }
        catch (Exception e)
        {
            caught = e;
        }

        CrashLog.Write(caught, "Could not open X");
        CrashLog.Write(null, "Second");
        var text = File.ReadAllText(CrashLog.File);
        Assert.Contains("Could not open X", text);
        Assert.Contains("InvalidOperationException: Boom", text);
        Assert.Contains("at Styria.Tests.CrashLogTests", text);
        Assert.Contains("Second", text);
    }

    [Fact]
    public void A_log_that_grows_too_large_is_kept_as_the_old_one_and_started_again()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(CrashLog.File)!);
        File.WriteAllText(CrashLog.File, new string('x', 600 * 1024));

        CrashLog.Write(null, "Fresh");
        Assert.True(File.Exists(CrashLog.File + ".old"));
        Assert.True(new FileInfo(CrashLog.File).Length < 100 * 1024);
        Assert.Contains("Fresh", File.ReadAllText(CrashLog.File));
    }

    [Fact]
    public void A_log_that_cannot_be_written_does_not_throw()
    {
        // A file where its folder should be.
        var blocked = Path.Combine(_folder, "blocked");
        File.WriteAllText(blocked, "");
        CrashLog.File = Path.Combine(blocked, "styria.log");
        CrashLog.Write(new InvalidOperationException("x"), "Cannot be kept");
    }
}
