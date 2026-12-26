using System.Text;

namespace Styria.App;

/// <summary>
/// Keeps what went wrong, with the stack, where it can be sent to whoever mends it. What is shown
/// to the user is the message alone; the rest would be lost without this.
/// </summary>
public static class CrashLog
{
    private const long MostBytes = 512 * 1024;
    private static readonly object Gate = new();

    /// <summary>Where the log is kept; tests put it elsewhere.</summary>
    public static string File { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Styria", "logs", "styria.log");

    /// <summary>Adds an entry. Failing to write it is not a reason to fail again, so it never throws.</summary>
    /// <param name="error">The exception that was thrown, or null if there was none.</param>
    /// <param name="what">What was being done.</param>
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

    /// <summary>Has what nobody caught written down before the program goes on or goes down.</summary>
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
