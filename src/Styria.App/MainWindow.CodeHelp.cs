using Styria.Code;
using Styria.Model;
using Styria.Preview;
using Avalonia.Threading;

namespace Styria.App;

/// <summary>This class gives C# suggestions and compile errors, once the project is read.</summary>
public sealed partial class MainWindow
{
    private CodeHelp? _help;

    private string? _helpFor;

    /// <summary>This property is the reading of the project that is under way or done.</summary>
    /// <remarks>It applies only if the file has code.</remarks>
    public Task CodeHelpLoading { get; private set; } = Task.CompletedTask;

    /// <summary>This property is the last check of the code for errors.</summary>
    public Task CodeChecking { get; private set; } = Task.CompletedTask;

    private void ForgetCodeHelp()
    {
        _help = null;
        _helpFor = null;
        CodeHelpLoading = Task.CompletedTask;
    }

    /// <summary>This method reads the project in the background.</summary>
    /// <remarks>It reads again if the project's files have changed.</remarks>
    private void LoadCodeHelp()
    {
        if (_path is null || _codeText is null || !CodeHelpLoading.IsCompleted)
            return;
        if (_helpFor == _path && (_help is null || !_help.IsStale(CodePath)))
            return;
        if (ProjectFile() is not { } project)
            return;
        _helpFor = _path;
        CodeHelpLoading = Load(project, _path);
    }

    private async Task Load(string project, string path)
    {
        try
        {
            var help = await Task.Run(() => CodeHelp.LoadAsync(project));
            // Another file may have been opened meanwhile.
            if (_path != path)
                return;
            _help = help;
            MarkCodeErrors();
        }
        catch (Exception e)
        {
            // MSBuild, Roslyn and generators fail in many ways; editing goes on without them.
            CrashLog.Write(e, $"No C# suggestions for {project}");
            _status.Text = $"No C# suggestions: {e.Message}";
        }
    }

    /// <summary>This method lists the named controls of the project's XAML files.</summary>
    /// <returns>The XAML classes of the project.</returns>
    /// <remarks>The open file is taken as it stands now.</remarks>
    private List<XamlClass> XamlClasses()
    {
        var found = new List<XamlClass>();
        if (_document is null || _path is null)
            return found;
        if (Declared(_document) is { } open)
            found.Add(open);
        return found;
    }

    private static XamlClass? Declared(XamlDocument document)
    {
        var name = document.Elements[0].Attributes
            .FirstOrDefault(a => a.Name.EndsWith(":Class", StringComparison.Ordinal))?.Value;
        if (name is null)
            return null;
        var controls = new List<NamedControl>();
        foreach (var element in document.Elements)
        {
            var called = element.Attributes.FirstOrDefault(a => a.Name is "Name" or "x:Name")?.Value;
            if (called is not null && XamlPreview.TypeName(element.NamespaceUri, element.LocalName) is { } type)
                controls.Add(new NamedControl(called, type));
        }

        return new XamlClass(name, controls);
    }

    private void MarkCodeErrors()
    {
        var syntax = _codeText is null ? [] : CodeBehind.SyntaxErrors(_codeText)
            .Select(e => new EditorError(e.Line, e.Column, e.Message)).ToList();
        if (syntax.Count > 0 || _help is null || _codeText is null)
            ShowCodeErrors(syntax);
        else
            CodeChecking = Check(_help, _codeText);
    }

    private async Task Check(CodeHelp help, string text)
    {
        try
        {
            var errors = await help.ErrorsAsync(CodePath, text, XamlClasses());
            if (_codeText == text && _help == help)
                ShowCodeErrors([.. errors.Select(e => new EditorError(e.Line, e.Column, e.Message))]);
        }
        catch (Exception e)
        {
            _status.Text = $"Could not check the code: {e.Message}";
        }
    }

    private void ShowCodeErrors(IReadOnlyList<EditorError> errors)
    {
        var all = With(errors, _buildCode);
        _csharp.SetErrors(all);
        Mark(_codeTab, all.Count > 0);
        ShowProblems();
    }

    private async Task<Suggestions?> SuggestCode(string text, int offset, char? typed)
    {
        if (_help is null)
            return null;
        try
        {
            var found = await _help.CompleteAsync(CodePath, text, offset, typed, XamlClasses());
            return found is null ? null
                : new Suggestions(found.Start, [.. found.Words.Select(w => new Suggestion(w, w))]);
        }
        catch (Exception e)
        {
            _status.Text = $"No suggestions: {e.Message}";
            return null;
        }
    }
}
