namespace Styria.Code;

/// <summary>This class builds a project, one build at a time.</summary>
/// <remarks>
/// A build asked for while another is under way is not started alongside it. One more is made when it
/// ends, however often it was asked for, so that what was saved last is what was built last.
/// </remarks>
public sealed class BuildCoordinator(IDotnetRunner? runner = null)
{
    private bool _again;

    /// <summary>This property is the build under way, or the last one done.</summary>
    public Task Building { get; private set; } = Task.CompletedTask;

    /// <summary>This property tells whether a build is under way.</summary>
    public bool IsBuilding => !Building.IsCompleted;

    /// <summary>This method builds a project, or builds it again once the build under way ends.</summary>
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
