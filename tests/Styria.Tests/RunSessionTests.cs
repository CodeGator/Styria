using System.Diagnostics;
using Styria.Code;

namespace Styria.Tests;

public class RunSessionTests
{
    [Fact]
    public void A_run_is_busy_from_its_beginning_to_its_end()
    {
        var run = new RunSession();
        Assert.False(run.Busy);

        run.Begin();
        Assert.True(run.Busy);
        Assert.Null(run.App);

        run.End();
        Assert.False(run.Busy);
    }

    [Theory]
    [InlineData(0, new string[0], "Hello closed.")]
    [InlineData(0, new[] { "ready", "bye" }, "Hello closed. Last line: bye")]
    [InlineData(3, new string[0], "Hello ended with code 3. ")]
    [InlineData(1, new[] { "starting", "Unhandled Exception: Boom", "at X.Y()", "at Z()" }, "Hello ended with code 1. Unhandled Exception: Boom")]
    [InlineData(1, new[] { "a", "b" }, "Hello ended with code 1. b")]
    public void How_the_app_ended_is_told_from_what_it_said(int code, string[] lines, string expected)
    {
        var run = new RunSession();
        run.Begin();
        foreach (var line in lines)
            run.Record(line);
        Assert.Equal(expected, run.Outcome("Hello", code));
    }

    [Fact]
    public void The_first_failure_line_is_kept_not_the_last()
    {
        var run = new RunSession();
        run.Record("FirstException: one");
        run.Record("SecondException: two");
        Assert.Equal("Hello ended with code 1. FirstException: one", run.Outcome("Hello", 1));
    }

    [Fact]
    public void A_launch_forgets_what_the_last_app_said_and_hands_on_each_line()
    {
        var run = new RunSession();
        run.Record("old Exception");
        var told = new List<string>();
        using var process = run.Launch(read =>
        {
            read("fresh");
            return Sleeper();
        }, told.Add);
        try
        {
            Assert.Same(process, run.App);
            Assert.Equal(["fresh"], told);
            Assert.True(run.Busy);
            Assert.Equal("Hello ended with code 2. fresh", run.Outcome("Hello", 2));
        }
        finally
        {
            process.Kill(true);
        }
    }

    [Fact]
    public async Task An_app_stopped_from_here_is_said_to_be_stopped()
    {
        var run = new RunSession();
        run.Begin();
        using var process = run.Launch(_ => Sleeper(), _ => { });

        run.Stop();
        await process.WaitForExitAsync();
        Assert.True(run.Stopped);
        Assert.Equal("Hello stopped.", run.Outcome("Hello", -1));

        run.End();
        Assert.Null(run.App);
    }

    [Fact]
    public void Stopping_with_no_app_does_nothing_and_a_new_run_starts_clean()
    {
        var run = new RunSession();
        run.Begin();
        run.Stop();
        Assert.False(run.Stopped);

        using var process = run.Launch(_ => Sleeper(), _ => { });
        run.Stop();
        Assert.True(run.Stopped);
        process.WaitForExit();
        run.End();

        run.Begin();
        Assert.False(run.Stopped);
    }

    [Fact]
    public void An_app_that_ended_by_itself_is_not_said_to_have_been_stopped()
    {
        var run = new RunSession();
        run.Begin();
        using var process = run.Launch(_ => Sleeper(), _ => { });
        process.Kill(true);
        process.WaitForExit();

        run.Stop();
        Assert.False(run.Stopped);
        Assert.Equal("Hello closed.", run.Outcome("Hello", 0));
    }

    private static Process Sleeper()
    {
        var start = OperatingSystem.IsWindows()
            ? new ProcessStartInfo("powershell", ["-NoProfile", "-Command", "Start-Sleep 60"])
            : new ProcessStartInfo("sleep", ["60"]);
        start.CreateNoWindow = true;
        return Process.Start(start)!;
    }
}
