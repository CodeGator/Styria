using System.Diagnostics;
using System.Text;
using System.Xml;
using Styria.Code;
using Styria.Model;
using Styria.Preview;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Threading;

namespace Styria.App;

/// <summary>This class keeps the XAML and C# being edited, and gets them to and from disk.</summary>
public sealed partial class MainWindow
{
    private const int MaxCodeBytes = 4 * 1024 * 1024;

    private readonly DispatcherTimer _xamlTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };
    private readonly DispatcherTimer _codeTimer = new() { Interval = TimeSpan.FromMilliseconds(500) };

    /// <summary>This field holds XAML typed while it can't be drawn.</summary>
    /// <remarks>The design stays at the last XAML that could be.</remarks>
    private string? _draft;

    /// <summary>This field tells whether the last change was typed.</summary>
    /// <remarks>A run of typing is undone as one.</remarks>
    private bool _typing;

    private string? _codeText;
    private byte[] _codeSaved = [];
    private bool _codeHasMark;

    private string? ClassName =>
        _document?.Elements[0].Attributes.FirstOrDefault(a => a.Name.EndsWith(":Class", StringComparison.Ordinal))?.Value;

    private string CodePath => _path + ".cs";

    private bool XamlDirty => _document is not null
        && !_document.Encode(_draft ?? _document.Text).AsSpan().SequenceEqual(_saved);

    private bool CodeDirty => _codeText is not null && !EncodeCode(_codeText).AsSpan().SequenceEqual(_codeSaved);

    private bool Dirty => XamlDirty || CodeDirty;

    /// <summary>This method takes in what has just been typed, without waiting for a pause.</summary>
    public void ApplyTyping()
    {
        if (_codeTimer.IsEnabled)
        {
            _codeTimer.Stop();
            MarkCodeErrors();
        }

        if (!_xamlTimer.IsEnabled)
            return;
        _xamlTimer.Stop();
        ApplyXaml(_xaml.Text);
    }

    /// <summary>This method takes in the code file, and reports what that changes.</summary>
    public void CheckCode()
    {
        try
        {
            var disk = CodeOnDisk();
            if (CodeDirty && CodeChangedOnDisk(disk))
                Ask($"{Path.GetFileName(CodePath)} has changed on disk, and you have unsaved changes.");
            else if (!CodeDirty && (disk is null || CodeChangedOnDisk(disk)))
                TakeCode(disk);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or DecoderFallbackException)
        {
            _status.Text = e.Message;
        }

        LoadCodeHelp();
        MarkCodeErrors();
        ScanCode();
        ShowMissing();
        ShowProperties();
        RefreshCode();
        ShowTitle();
    }

    /// <summary>This method takes in a change made outside Styria.</summary>
    /// <remarks>It does so at once if nothing of ours would be lost, and otherwise asks.</remarks>
    public void CheckDisk()
    {
        ApplyTyping();
        try
        {
            if (ChangedOnDisk() is null)
                _conflict.IsVisible = false;
            else if (XamlDirty)
                Ask($"{Path.GetFileName(_path)} has changed on disk, and you have unsaved changes.");
            else
                Reload();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            // An editor may still be writing it; the next look, or saving, will try again.
            _status.Text = e.Message;
        }

        CheckCode();
    }

    /// <summary>This method takes the files as they are on disk.</summary>
    /// <remarks>Undo brings back what was here before.</remarks>
    public void Reload()
    {
        if (_document is null || _path is null)
            return;
        try
        {
            var code = CodeOnDisk();
            if (CodeChangedOnDisk(code))
                TakeCode(code);
            if (ChangedOnDisk() is not { } bytes)
            {
                _conflict.IsVisible = false;
                ShowTitle();
                return;
            }

            var document = XamlDocument.FromBytes(bytes);
            var preview = XamlPreview.Load(document, _project, _path);
            _xamlTimer.Stop();
            _draft = null;
            _typing = false;
            _undo.Add((_document.ToBytes(), _selected));
            _redo.Clear();
            _saved = bytes;
            _conflict.IsVisible = false;
            // Keep the selection if that place still holds the same kind of element.
            var selected = _selected is { } id && id < document.Elements.Count
                && document.Elements[id].Name == _document.Elements[id].Name ? _selected : null;
            ShowXamlError([]);
            _xaml.SetText(document.Text);
            Show(document, preview, selected);
            if (Trying)
                _trial.Show(document, _project, _path);
            _status.Text = "Reloaded: the file changed on disk. Undo brings back what you had.";
        }
        catch (Exception e)
        {
            CrashLog.Write(e, $"The file changed on disk but can't be loaded: {_path}");
            Ask($"The file changed on disk but can't be loaded: {e.Message}");
        }
    }

    /// <summary>This method goes on with what is here.</summary>
    /// <remarks>The next save replaces what is on disk.</remarks>
    public void KeepMine()
    {
        try
        {
            if (ChangedOnDisk() is { } bytes)
                _saved = bytes;
            if (CodeOnDisk() is { } code)
                _codeSaved = code;
            _conflict.IsVisible = false;
            ShowTitle();
            _status.Text = "Keeping your version. Save to replace the one on disk.";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _status.Text = e.Message;
        }
    }

    /// <summary>This method saves what is on screen to the open files.</summary>
    public void Save()
    {
        if (_document is null || _path is null)
            return;
        ApplyTyping();
        try
        {
            if (ChangedOnDisk() is not null)
            {
                Ask($"Not saved: {Path.GetFileName(_path)} has changed on disk.");
                return;
            }

            var disk = CodeOnDisk();
            if (CodeChangedOnDisk(disk))
            {
                if (CodeDirty)
                {
                    Ask($"Not saved: {Path.GetFileName(CodePath)} has changed on disk.");
                    return;
                }

                TakeCode(disk);
            }

            var changed = XamlDirty || CodeDirty;

            // The code first: XAML naming a method that isn't there would stop the project building.
            if (CodeDirty)
            {
                var code = EncodeCode(_codeText!);
                SafeFile.Write(CodePath, code);
                _codeSaved = code;
            }

            var bytes = _document.Encode(_draft ?? _document.Text);
            SafeFile.Write(_path, bytes);
            _saved = bytes;
            _typing = false;
            _conflict.IsVisible = false;
            CheckCode();
            BackUp();
            _status.Text = _draft is not null || _csharp.Errors.Count > 0 ? $"Saved {_path}, with errors in it." : $"Saved {_path}";
            if (changed)
                Build();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or DecoderFallbackException)
        {
            _status.Text = $"Could not save: {e.Message}";
        }
    }

    /// <summary>This method shows the Code tab only when there is code to show.</summary>
    public void RefreshCode()
    {
        _codeTab.IsVisible = _codeText is not null;
        if (!_codeTab.IsVisible && _views.SelectedIndex == 3)
            _views.SelectedIndex = 0;
        else if (_code.IsVisible)
            ShowCode();
    }

    /// <summary>This method names an event's handler.</summary>
    /// <param name="id">The id of the element.</param>
    /// <param name="eventName">The name of the event.</param>
    /// <param name="method">The name of the handler.</param>
    /// <remarks>It writes the handler into the code if no such method exists.</remarks>
    public void Handle(int id, string eventName, string method)
    {
        if (_document is null || Blocked()
            || XamlPreview.EventsOf(_document, id).FirstOrDefault(e => e.Name == eventName) is not { } info)
            return;
        method = method.Trim();
        if (method.Length == 0)
        {
            // Only the XAML lets go; the method is left, as it may hold work.
            Reset(id, eventName);
            return;
        }

        try
        {
            var code = ReadCode();
            var all = ScanCode();
            if (code.Has(method) || all?.Members.Contains(method) == true)
            {
                if (!(all?.HandlersFor(info.ArgsTypes) ?? code.HandlersFor(info.ArgsTypes)).Contains(method))
                    throw new InvalidDataException($"{method} exists but can't handle {eventName}.");
            }
            else
            {
                code.Add(new Handler(method, info.ArgsNamespace, info.ArgsType));
                SetCode(code.Text);
                ScanCode();
            }

            Change(id, eventName, method);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _status.Text = e.Message;
            ShowProperties();
        }
    }

    /// <summary>This method answers a double-click on an event.</summary>
    /// <param name="id">The id of the element.</param>
    /// <param name="eventName">The name of the event.</param>
    /// <remarks>It makes a handler if there is none, and shows it in the code.</remarks>
    public void Activate(int id, string eventName)
    {
        if (_document is null || Blocked())
            return;
        var element = _document.Elements[id];
        var method = element.Attributes.FirstOrDefault(a => a.Name == eventName)?.Value;
        try
        {
            if (method is null)
            {
                var code = ReadCode();
                var owner = element.Attributes.FirstOrDefault(a => a.Name is "Name" or "x:Name")?.Value
                    ?? element.LocalName;
                var name = $"{owner}_{eventName}";
                var all = ScanCode();
                for (var i = 1; code.Has(name) || all?.Members.Contains(name) == true; i++)
                    name = $"{owner}_{eventName}{i}";
                Handle(id, eventName, name);
                if (!ReadCode().Has(name))
                    return;
                method = name;
            }
            else if (ReadCode().LineOf(method) is null)
            {
                var found = ScanCode()?.Methods.FirstOrDefault(m => m.Name == method);
                _status.Text = found is null
                    ? $"{method} isn't in the code."
                    : $"{method} is in {Path.GetFileName(found.File)}.";
                ShowMissing();
                return;
            }

            _views.SelectedIndex = 3;
            ShowCode(method);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _status.Text = e.Message;
        }
    }

    /// <summary>This method tells whether the system may be asked to open a file for editing.</summary>
    /// <param name="path">The path of the file.</param>
    /// <returns>True if the file may be opened for editing; otherwise, false.</returns>
    /// <remarks>
    /// It opens a file as its type is set to be opened, which for a type that runs is running it.
    /// </remarks>
    internal static bool IsEditable(string path) =>
        Path.GetExtension(path).Equals(".cs", StringComparison.OrdinalIgnoreCase) && File.Exists(path)
        && (File.GetAttributes(path) & FileAttributes.Directory) == 0;

    private void SetUpEditors()
    {
        _xamlTimer.Tick += (_, _) => ApplyTyping();
        _codeTimer.Tick += (_, _) => ApplyTyping();
        _xaml.Edited += () =>
        {
            ForgetXamlBuildErrors();
            _xamlTimer.Stop();
            _xamlTimer.Start();
        };
        _csharp.Edited += () =>
        {
            _codeText = _csharp.Text;
            _buildCode = [];
            _codeTimer.Stop();
            _codeTimer.Start();
            ShowTitle();
        };
        _xaml.Clicked += SelectAt;
        _xaml.SuggestWith((text, offset, _) => Task.FromResult(XamlPreview.Suggest(text, offset,
            types => _class?.HandlersFor(types) ?? [])), "<\"'.{/");
        _csharp.SuggestWith(SuggestCode, "._");

        var open = new Button { Content = "Open in editor", HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(8, 4) };
        open.Click += (_, _) => OpenInEditor();
        DockPanel.SetDock(open, Avalonia.Controls.Dock.Top);
        _code.Children.Add(open);
        _code.Children.Add(_csharp);
    }

    private void ApplyXaml(string text)
    {
        if (_document is null)
            return;
        if (text == _document.Text)
        {
            _draft = null;
            ShowXamlError([]);
            return;
        }

        try
        {
            var bytes = _document.Encode(text);
            var document = XamlDocument.FromBytes(bytes);
            var preview = XamlPreview.Load(document, _project, _path);
            if (!_typing)
            {
                _undo.Add((_document.ToBytes(), _selected));
                if (_undo.Count > MaxUndo)
                    _undo.RemoveAt(0);
            }

            _typing = true;
            _redo.Clear();
            _draft = null;
            var selected = _selected is { } id && id < document.Elements.Count
                && document.Elements[id].Name == _document.Elements[id].Name ? _selected : null;
            ShowXamlError([]);
            Show(document, preview, selected);
            _status.Text = "Applied your XAML. Not saved.";
            // A file that opened broken has only now said what its class is.
            if (_codeText is null)
                CheckCode();
        }
        catch (Exception e)
        {
            _draft = text;
            ShowXamlError([Locate(e, text)]);
            _status.Text = "The XAML has an error. The design shows the last version that worked.";
        }
    }

    /// <summary>This method finds where in the text an error is, as far as the exception says.</summary>
    /// <param name="error">The exception that was thrown.</param>
    /// <param name="text">The text that was read.</param>
    /// <returns>The error, with its place.</returns>
    private static EditorError Locate(Exception error, string text)
    {
        for (var e = error; e is not null; e = e.InnerException)
        {
            var line = e is XmlException xml ? xml.LineNumber : e.GetType().GetProperty("LineNumber")?.GetValue(e) as int?;
            if (line is > 0)
            {
                var column = e is XmlException at ? at.LinePosition : e.GetType().GetProperty("LinePosition")?.GetValue(e) as int?;
                return new EditorError(line.Value, column ?? 1, e.Message);
            }
        }

        // Ask the XML reader, which says where.
        try
        {
            using var reader = XmlReader.Create(new StringReader(text), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            while (reader.Read())
            {
            }
        }
        catch (XmlException e)
        {
            return new EditorError(Math.Max(1, e.LineNumber), Math.Max(1, e.LinePosition), e.Message);
        }

        return new EditorError(1, 1, error.Message);
    }

    private void ShowXamlError(IReadOnlyList<EditorError> errors)
    {
        var all = With(errors, _buildXaml);
        _xaml.SetErrors(all);
        Mark(_xamlTab, all.Count > 0);
        EnablePanes();
        ShowTitle();
    }

    private static void Mark(Avalonia.Controls.Primitives.TabStripItem tab, bool wrong)
    {
        if (wrong)
            tab.Foreground = Brushes.Red;
        else
            tab.ClearValue(Avalonia.Controls.Primitives.TemplatedControl.ForegroundProperty);
    }

    /// <summary>This method turns off what edits the design while it is tried or the XAML is broken.</summary>
    private void EnablePanes()
    {
        foreach (var pane in _editing)
            pane.IsEnabled = !Trying && _draft is null;
        _overlay.IsEnabled = _draft is null;
        UpdateButtons();
    }

    /// <summary>This method tells whether a change would overwrite typed text that can't be drawn.</summary>
    /// <returns>True if the change would be lost; otherwise, false.</returns>
    private bool Blocked()
    {
        ApplyTyping();
        if (_draft is null)
            return false;
        _status.Text = "Fix the XAML error first.";
        return true;
    }

    private void ShowXaml()
    {
        if (_document is null)
            return;
        // Never over what is being typed.
        if (!_xamlTimer.IsEnabled && _draft is null)
        {
            _xaml.SetText(_document.Text);
            var element = _selected is { } id ? _document.Elements[id] : null;
            _xaml.Highlight(element?.Start ?? 0, element?.End ?? 0);
        }
    }

    /// <summary>This method selects the innermost element at a position in the text.</summary>
    /// <param name="position">The position in the text.</param>
    private void SelectAt(int position)
    {
        if (!Trying && !_xamlTimer.IsEnabled && _draft is null
            && _document?.Elements.LastOrDefault(e => e.Start <= position && position < e.End) is { } element
            && element.Id != _selected)
            Select(element.Id);
    }

    private byte[] EncodeCode(string text) =>
        [.. _codeHasMark ? Encoding.UTF8.Preamble : [], .. new UTF8Encoding(false).GetBytes(text)];

    /// <summary>This method reads the code file's bytes, if there is one that can be edited here.</summary>
    /// <returns>The bytes, or null if there is no code file to edit.</returns>
    private byte[]? CodeOnDisk()
    {
        if (_path is null || ClassName is null || !File.Exists(CodePath))
            return null;
        if (new FileInfo(CodePath).Length > MaxCodeBytes)
            throw new InvalidDataException("The code file is too large.");
        // The same array if the file is as it was, so that nothing is made of it again.
        return DiskFile.Read(CodePath, _codeSaved);
    }

    private void TakeCode(byte[]? bytes)
    {
        if (bytes is null)
        {
            _codeText = null;
            _codeSaved = [];
            return;
        }

        var mark = bytes.AsSpan().StartsWith(Encoding.UTF8.Preamble);
        // Refuse what isn't UTF-8 rather than spoil it on saving.
        var text = new UTF8Encoding(false, true).GetString(bytes.AsSpan(mark ? 3 : 0));
        (_codeHasMark, _codeSaved, _codeText) = (mark, bytes, text);
        _csharp.SetText(text);
    }

    private bool CodeChangedOnDisk(byte[]? disk) => disk is not null && !disk.AsSpan().SequenceEqual(_codeSaved);

    private ClassCode? ScanCode()
    {
        try
        {
            _class = _codeText is not null && ClassName is { } name ? ClassCode.Read(CodePath, name, _codeText) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _class = null;
            _status.Text = e.Message;
        }

        return _class;
    }

    /// <summary>This method lights up a method in the code.</summary>
    /// <param name="method">The name of the method, or null to choose one.</param>
    /// <remarks>It picks the one asked for, or else one the selected element names.</remarks>
    private void ShowCode(string? method = null)
    {
        if (_codeText is null)
            return;
        _csharp.SetText(_codeText);
        try
        {
            var code = ReadCode();
            var values = method is not null ? [method]
                : _selected is { } id ? _document!.Elements[id].Attributes.Select(a => a.Value) : [];
            var span = values.Select(code.SpanOf).FirstOrDefault(found => found is not null);
            _csharp.Highlight(span?.Start ?? 0, span?.End ?? 0);
        }
        catch (InvalidDataException)
        {
            // Its errors are already marked.
            _csharp.Highlight(0, 0);
        }
    }

    private void SetCode(string text)
    {
        _codeText = text;
        _csharp.SetText(text);
        MarkCodeErrors();
    }

    private void OpenInEditor()
    {
        if (!IsEditable(CodePath))
        {
            _status.Text = $"{Path.GetFileName(CodePath)} is not a C# file that exists, so it is not opened.";
            return;
        }

        try
        {
            using var _ = Process.Start(new ProcessStartInfo(CodePath) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or IOException)
        {
            _status.Text = e.Message;
        }
    }

    /// <summary>This method reads the code as it is being edited.</summary>
    /// <returns>The code being edited.</returns>
    private CodeBehind ReadCode()
    {
        if (_codeText is null || ClassName is not { } name)
            throw new InvalidDataException("This file has no code-behind: it needs x:Class and a .axaml.cs file.");
        return CodeBehind.FromBytes(EncodeCode(_codeText), name);
    }
}
