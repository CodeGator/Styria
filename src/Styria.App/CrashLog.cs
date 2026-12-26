using System.Text;

namespace Styria.App;

/// <summary>This class records what went wrong, with the stack, for whoever fixes it.</summary>
/// <remarks>The user is shown only the message, so the rest would be lost without this log.</remarks>
public static class CrashLog
{
    private const long MostBytes = 512 * 1024;
    private static readonly object Gate = new();

    /// <summary>This property gets or sets where the log is kept.</summary>
    /// <remarks>Tests put it elsewhere.</remarks>
    public static string File { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Styria", "logs", "styria.log");

    /// <summary>This method adds an entry to the log.</summary>
    /// <param name="error">The exception that was thrown, or null if there was none.</param>
    /// <param name="what">What was being done.</param>
    /// <remarks>Failing to write an entry is never a reason to fail again, so it never throws.</remarks>
    public static void Write(Exception? error, string what)
    {
        try
        {
            lock (Gate)
            {
                Directory.CreateDirectory(Path.GetDirectoryName(File)!);
                // One older log is kept, so that the file cannot grow without end.
                if (System.IO.File.Exists(File) && new FileInfo(File).Length > MostBytes)
                    System.IO.File.Move(File, File + ".old", overwrite: true);
                var entry = new StringBuilder()
                    .Append(DateTime.Now.ToString("s")).Append(' ').AppendLine(what)
                    .AppendLine(error?.ToString() ?? "(no exception)")
                    .AppendLine();
                System.IO.File.AppendAllText(File, entry.ToString());
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or NotSupportedException or ArgumentException)
        {
        }
    }

    /// <summary>This method writes down anything nobody caught.</summary>
    /// <remarks>It does so before the program goes on or goes down.</remarks>
    public static void Watch()
    {
        AppDomain.CurrentDomain.UnhandledException += (_, e) =>
            Write(e.ExceptionObject as Exception, e.IsTerminating ? "Unhandled exception (the program ended)" : "Unhandled exception");
        TaskScheduler.UnobservedTaskException += (_, e) =>
        {
            Write(e.Exception, "A task failed and nobody was waiting for it");
            e.SetObserved();
        };
    }
}
