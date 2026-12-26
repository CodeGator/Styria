using System.Diagnostics;

namespace Styria.Code;

/// <summary>What a run of <c>dotnet</c> left behind.</summary>
/// <param name="ExitCode">The exit code, or -1 if it was stopped for taking too long.</param>
/// <param name="Output">Everything it wrote to standard output.</param>
/// <param name="Error">Everything it wrote to standard error.</param>
/// <param name="TimedOut">Whether it was killed for outstaying its limit.</param>
public sealed record DotnetResult(int ExitCode, string Output, string Error, bool TimedOut)
{
    /// <summary>Whether it ended well, before its limit.</summary>
    public bool Succeeded => ExitCode == 0 && !TimedOut;
}

/// <summary>Runs the <c>dotnet</c> command, so that what needs it can be tried without it.</summary>
public interface IDotnetRunner
{
    /// <summary>Runs <c>dotnet</c> to its end, or kills it, and what it started, once it has had <paramref name="limit"/>.</summary>
    /// <param name="workingDirectory">The folder to run in.</param>
    /// <param name="arguments">The arguments to give dotnet.</param>
    /// <param name="limit">How long to wait before killing it.</param>
    /// <param name="cancel">Cancels the run.</param>
    /// <returns>What dotnet wrote and how it ended.</returns>
    /// <exception cref="OperationCanceledException"><paramref name="cancel"/> was cancelled; the process is killed first.</exception>
    /// <exception cref="System.ComponentModel.Win32Exception">The command could not be started.</exception>
    Task<DotnetResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments, TimeSpan limit,
        CancellationToken cancel = default);
}

/// <summary>
/// The real thing. Both streams are read as it runs, so that it can't stall on a full pipe, and
/// whatever it says on standard error is kept for explaining a failure.
/// </summary>
public sealed class DotnetRunner : IDotnetRunner
{
    /// <summary>A generous limit for work that is not a build.</summary>
    public static readonly TimeSpan Query = TimeSpan.FromSeconds(90);

    /// <summary>What the rest of Styria runs <c>dotnet</c> with; tests put a fake here.</summary>
    public static IDotnetRunner Default { get; set; } = new DotnetRunner();

    /// <inheritdoc/>
    public async Task<DotnetResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments, TimeSpan limit,
        CancellationToken cancel = default)
    {
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = workingDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true,
        };
        foreach (var argument in arguments)
            start.ArgumentList.Add(argument);

        using var process = Process.Start(start) ?? throw new InvalidOperationException("dotnet did not start.");
        var output = process.StandardOutput.ReadToEndAsync(CancellationToken.None);
        var error = process.StandardError.ReadToEndAsync(CancellationToken.None);
        using var patience = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        patience.CancelAfter(limit);
        try
        {
            await process.WaitForExitAsync(patience.Token);
        }
        catch (OperationCanceledException)
        {
            Stop(process);
            if (cancel.IsCancellationRequested)
                throw;
            return new DotnetResult(-1, "", "", TimedOut: true);
        }

        // The streams end when what it started has closed them too.
        return new DotnetResult(process.ExitCode, await output, await error, TimedOut: false);
    }

    private static void Stop(Process process)
    {
        try
        {
            process.Kill(entireProcessTree: true);
        }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            // It ended by itself in the meantime.
        }
    }
}
