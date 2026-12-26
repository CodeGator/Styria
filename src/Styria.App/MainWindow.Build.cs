using Styria.Code;

namespace Styria.App;

/// <summary>This class builds the project after a save, to get the compiler's verdict.</summary>
public sealed partial class MainWindow
{
    private IReadOnlyList<EditorError> _buildXaml = [];
    private IReadOnlyList<EditorError> _buildCode = [];
    private readonly BuildCoordinator _builds = new();

    /// <summary>This property is the build under way, or the last one done.</summary>
    public Task Building => _builds.Building;

    /// <summary>This method finds the project of the open file.</summary>
    /// <returns>The path of the project file, or null.</returns>
    /// <remarks>It gives nothing if the file has no project or its folder is not trusted.</remarks>
    private string? ProjectFile() => _path is null ? null : ProjectFileOf(_path);

    private void Build()
    {
        if (_path is null || ProjectFile() is not { } project)
            return;
        // Running it builds it itself; and while it runs, its files can't be written over.
        if (_run.Starting)
        {
            if (_run.App is not null)
                _status.Text = "Saved. Not built while your app is running.";
            return;
        }

        // One at a time; a save made meanwhile is built when this one is done.
        var path = _path;
        _builds.Request(project,
            () => _status.Text = $"Saved. Building {Path.GetFileNameWithoutExtension(project)}…",
            errors =>
            {
                // Another file may have been opened meanwhile.
                if (_path == path)
                    ShowBuild(errors);
            },
            e => _status.Text = $"Saved, but could not build: {e.Message}");
    }

    private void ShowBuild(IReadOnlyList<BuildError> errors)
    {
        List<EditorError> In(string file) => errors
            .Where(e => e.File is not null && Path.GetFullPath(e.File).Equals(file, StringComparison.OrdinalIgnoreCase))
            .Select(e => new EditorError(e.Line, e.Column, e.Message))
            .ToList();

        // Not over what has been typed since: its lines may no longer be the ones that were built.
        _buildXaml = XamlDirty ? [] : In(_path!);
        _buildCode = CodeDirty ? [] : In(Path.GetFullPath(CodePath));
        _buildElsewhere = errors.Where(e => e.File is null
            || !(Path.GetFullPath(e.File).Equals(_path, StringComparison.OrdinalIgnoreCase)
                || Path.GetFullPath(e.File).Equals(Path.GetFullPath(CodePath), StringComparison.OrdinalIgnoreCase))).ToList();
        ShowXamlError(_xaml.Errors.Where(_ => _draft is not null).ToList());
        MarkCodeErrors();

        if (errors.Count == 0)
        {
            _status.Text = "Saved and built.";
            // What the code can refer to may have changed.
            _helpFor = null;
            LoadCodeHelp();
            return;
        }

        var first = errors[0];
        var where = first.File is null ? "" : $"{Path.GetFileName(first.File)} line {first.Line}: ";
        _status.Text = $"Saved. Build failed with {errors.Count} error(s). {where}{first.Message}";
    }

    /// <summary>This method drops the last build's errors once the text they were in changes.</summary>
    private void ForgetXamlBuildErrors()
    {
        if (_buildXaml.Count == 0)
            return;
        _buildXaml = [];
        ShowXamlError(_draft is null ? [] : _xaml.Errors);
    }

    /// <summary>This method combines what is known now with what the build found on other lines.</summary>
    /// <param name="now">What is known now.</param>
    /// <param name="built">What the build found.</param>
    /// <returns>The errors to show.</returns>
    private static List<EditorError> With(IReadOnlyList<EditorError> now, IReadOnlyList<EditorError> built) =>
        [.. now, .. built.Where(b => now.All(n => n.Line != b.Line))];
}
