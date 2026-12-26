using Styria.Code;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Media;

namespace Styria.App;

/// <summary>This class lists every known error in one place.</summary>
public sealed partial class MainWindow
{
    private readonly ListBox _problems = new();
    private IReadOnlyList<BuildError> _buildElsewhere = [];

    /// <summary>This property lists what is wrong.</summary>
    public IReadOnlyList<Problem> Problems { get; private set; } = [];

    /// <summary>This method shows where a problem is, if its file is open here.</summary>
    /// <param name="problem">The problem to show.</param>
    public void GoTo(Problem problem)
    {
        var editor = problem.File.Equals(_path, StringComparison.OrdinalIgnoreCase) ? _xaml
            : _path is not null && problem.File.Equals(CodePath, StringComparison.OrdinalIgnoreCase) ? _csharp
            : null;
        if (editor is null)
        {
            _status.Text = problem.File.Length == 0 ? problem.Message : $"That is in {problem.File}, which isn't open here.";
            return;
        }

        _views.SelectedIndex = editor == _xaml ? 2 : 3;
        editor.GoTo(problem.Line, problem.Column);
    }

    private void SetUpProblems()
    {
        _problems.ItemTemplate = new FuncDataTemplate<Problem>((problem, _) => new TextBlock
        {
            Text = problem?.ToString(),
            TextWrapping = TextWrapping.Wrap,
        });
        _problems.DoubleTapped += (_, _) =>
        {
            if (_problems.SelectedItem is Problem problem)
                GoTo(problem);
        };
    }

    private void ShowProblems()
    {
        List<Problem> found = [];
        if (_path is not null && _document is not null)
        {
            found.AddRange(_xaml.Errors.Select(e => new Problem(_path, e.Line, e.Column, e.Message)));
            found.AddRange(_csharp.Errors.Select(e => new Problem(CodePath, e.Line, e.Column, e.Message)));
        }

        found.AddRange(_buildElsewhere.Select(e => new Problem(e.File ?? "", e.Line, e.Column, e.Message)));
        if (!found.SequenceEqual(Problems))
            _problems.ItemsSource = Problems = found;
        _errorText.Text = _document is null ? ""
            : found.Count switch { 0 => "No errors", 1 => "1 error", var n => $"{n} errors" };
    }

    /// <summary>This record is something wrong in a file, to be listed.</summary>
    /// <param name="File">The path of the file, or empty if it names no place.</param>
    /// <param name="Line">The line, from 1.</param>
    /// <param name="Column">The column, from 1.</param>
    /// <param name="Message">What is wrong.</param>
    public sealed record Problem(string File, int Line, int Column, string Message)
    {
        /// <summary>This method gives the problem as it is listed.</summary>
        /// <returns>The file and line, then what is wrong.</returns>
        public override string ToString() =>
            File.Length == 0 ? Message : $"{Path.GetFileName(File)}, line {Line}: {Message}";
    }
}
