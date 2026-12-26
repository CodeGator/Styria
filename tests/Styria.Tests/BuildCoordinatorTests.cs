using Styria.Code;

namespace Styria.Tests;

public class BuildCoordinatorTests
{
    private static readonly DotnetResult Clean = new(0, "", "", false);

    [Fact]
    public async Task Asks_made_during_a_build_become_one_more_build_and_only_the_last_is_told()
    {
        var runner = new Gated();
        var builds = new BuildCoordinator(runner);
        var started = 0;
        var told = new List<int>();

        Assert.True(builds.Request("C:/x/App.csproj", () => started++, e => told.Add(e.Count), _ => { }));
        Assert.True(builds.IsBuilding);
        Assert.False(builds.Request("C:/x/App.csproj", () => started++, e => told.Add(-1), _ => { }));
        Assert.False(builds.Request("C:/x/App.csproj", () => started++, e => told.Add(-1), _ => { }));

        await runner.Finish(0, Clean);
        // The second build, with the error that the first did not have.
        await runner.Finish(1, new DotnetResult(1, "A.axaml(1,2): error X1: Bad.", "", false));
        await builds.Building;

        Assert.Equal(2, runner.Started);
        Assert.Equal(2, started);
        Assert.Equal([1], told);
        Assert.False(builds.IsBuilding);
    }

    [Fact]
    public async Task A_build_asked_for_after_one_ended_is_a_new_one()
    {
        var runner = new Gated();
        var builds = new BuildCoordinator(runner);
        for (var i = 0; i < 2; i++)
        {
            Assert.True(builds.Request("C:/x/App.csproj", () => { }, _ => { }, _ => { }));
            await runner.Finish(i, Clean);
            await builds.Building;
        }

        Assert.Equal(2, runner.Started);
    }

    [Fact]
    public async Task A_build_that_cannot_be_made_is_told_as_a_failure()
    {
        var builds = new BuildCoordinator(new Throwing());
        Exception? why = null;
        var finished = false;
        builds.Request("C:/x/App.csproj", () => { }, _ => finished = true, e => why = e);
        await builds.Building;

        Assert.IsType<InvalidOperationException>(why);
        Assert.False(finished);
        Assert.False(builds.IsBuilding);
    }

    /// <summary>Builds that end only when the test says so.</summary>
    private sealed class Gated : IDotnetRunner
    {
        private readonly List<TaskCompletionSource<DotnetResult>> _runs = [];

        public int Started
        {
            get
            {
                lock (_runs)
                    return _runs.Count;
            }
        }

        public Task<DotnetResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments, TimeSpan limit,
            CancellationToken cancel = default)
        {
            var run = new TaskCompletionSource<DotnetResult>(TaskCreationOptions.RunContinuationsAsynchronously);
            lock (_runs)
                _runs.Add(run);
            return run.Task;
        }

        public async Task Finish(int which, DotnetResult result)
        {
            while (Started <= which)
                await Task.Yield();
            TaskCompletionSource<DotnetResult> run;
            lock (_runs)
                run = _runs[which];
            run.SetResult(result);
        }
    }

    private sealed class Throwing : IDotnetRunner
    {
        public Task<DotnetResult> RunAsync(string workingDirectory, IReadOnlyList<string> arguments, TimeSpan limit,
            CancellationToken cancel = default) => throw new InvalidOperationException("dotnet did not start.");
    }
}
