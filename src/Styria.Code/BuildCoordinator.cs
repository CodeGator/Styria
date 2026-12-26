namespace Styria.Code;

/// <summary>
/// Builds a project one build at a time. A build asked for while another is under way is not
/// started alongside it: one more is made when it ends, however often it was asked for, so that
/// what was saved last is what was built last.
/// </summary>
/// <remarks>
/// Ask from the thread that wants the answers: they are given on the context the first ask was
/// made on, which for a window is its own thread.
/// </remarks>
public sealed class BuildCoordinator(IDotnetRunner? runner = null)
{
    private bool _again;

    /// <summary>The build under way or last done.</summary>
    public Task Building { get; private set; } = Task.CompletedTask;

    /// <summary>Whether a build is under way.</summary>
    public bool IsBuilding => !Building.IsCompleted;

    /// <summary>Builds <paramref name="project"/>, or has it built again once the build under way ends.</summary>
    /// <param name="starting">Told as each build starts.</param>
    /// <param name="finished">Given what the last of the builds found; no errors if it succeeded.</param>
    /// <param name="failed">Given why a build could not be made at all.</param>
    /// <param name="project">The path of the project file.</param>
    /// <returns>True if a build was started, false if it was left to follow the one under way.</returns>
    public bool Request(string project, Action starting, Action<IReadOnlyList<BuildError>> finished, Action<Exception> failed)
    {
        if (IsBuilding)
        {
            _again = true;
            return false;
        }

        Building = BuildAsync(project, starting, finished, failed);
        return true;
    }

    private async Task BuildAsync(string project, Action starting, Action<IReadOnlyList<BuildError>> finished,
        Action<Exception> failed)
    {
        try
        {
            IReadOnlyList<BuildError> errors;
            do
            {
                _again = false;
                starting();
                errors = await Task.Run(() => ProjectBuild.RunAsync(project, runner));
            }
            while (_again);

            finished(errors);
        }
        catch (Exception e) when (e is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            failed(e);
        }
    }
}
