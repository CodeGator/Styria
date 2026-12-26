using System.Diagnostics;

namespace Styria.Code;

/// <summary>
/// One run of the user's app at a time: that it is being started or is running, whether it was
/// stopped from here, and what it said that tells how it ended.
/// </summary>
public sealed class RunSession
{
    private readonly object _lines = new();
    private string _said = "";
    private string _failure = "";

    /// <summary>Whether a run has begun and not yet ended: its build, start and wait.</summary>
    public bool Starting { get; private set; }

    /// <summary>The app, from when it has started until the run ends.</summary>
    public Process? App { get; private set; }

    /// <summary>Whether the run's app was ended from here rather than by itself.</summary>
    public bool Stopped { get; private set; }

    /// <summary>Whether the app's files are in use: it is being started or it is running.</summary>
    public bool Busy => Starting || App is not null;

    /// <summary>Notes that a run has begun.</summary>
    public void Begin()
    {
        Starting = true;
        Stopped = false;
    }

    /// <summary>Starts the project's app, remembering what it says.</summary>
    /// <param name="wrote">Told each line the app writes, from a background thread.</param>
    /// <param name="target">The path of the project file.</param>
    /// <returns>The running process.</returns>
    public Process Launch(string target, Action<string> wrote) =>
        Launch(read => ProjectRun.Start(target, read), wrote);

    /// <summary>Starts a process, remembering what it says.</summary>
    /// <param name="start">Starts the process, giving each line it writes to what it is given.</param>
    /// <param name="wrote">Told each line the process writes.</param>
    /// <returns>The running process.</returns>
    public Process Launch(Func<Action<string>, Process> start, Action<string> wrote)
    {
        lock (_lines)
            (_said, _failure) = ("", "");
        var process = start(line =>
        {
            Record(line);
            wrote(line);
        });
        Stopped = false;
        App = process;
        return process;
    }

    /// <summary>Takes in a line the app wrote.</summary>
    /// <param name="line">The line.</param>
    public void Record(string line)
    {
        lock (_lines)
        {
            _said = line;
            // The line that says what went wrong, rather than the end of where it went wrong.
            if (_failure.Length == 0 && line.Contains("Exception", StringComparison.Ordinal))
                _failure = line;
        }
    }

    /// <summary>Ends the app, and what it started, if it is running.</summary>
    /// <remarks>An app that ended by itself first is not said to have been stopped.</remarks>
    /// <exception cref="System.ComponentModel.Win32Exception">It could not be ended.</exception>
    public void Stop()
    {
        // Only what was started here, with the processes it started.
        Stopped = App is { HasExited: false };
        App?.Kill(true);
    }

    /// <summary>Notes that the run is over, however it ended.</summary>
    public void End()
    {
        App = null;
        Starting = false;
    }

    /// <summary>What to tell of how the app ended.</summary>
    /// <param name="what">What was run.</param>
    /// <param name="exitCode">The code the app ended with.</param>
    /// <returns>The words to show.</returns>
    public string Outcome(string what, int exitCode)
    {
        string said, failure;
        lock (_lines)
            (said, failure) = (_said, _failure);
        return Stopped ? $"{what} stopped."
            : exitCode == 0 ? $"{what} closed.{(said.Length > 0 ? $" Last line: {said}" : "")}"
            : $"{what} ended with code {exitCode}. {(failure.Length > 0 ? failure : said)}";
    }
}
