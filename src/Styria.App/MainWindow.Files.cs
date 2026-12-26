using System.Text;
using Styria.Code;
using Avalonia.Platform.Storage;

namespace Styria.App;

/// <summary>This class makes a new form, and saves one under another name.</summary>
public sealed partial class MainWindow
{
    private static readonly FilePickerFileType XamlFiles = new("Avalonia XAML") { Patterns = ["*.axaml"] };

    /// <summary>This method writes a new form and opens it.</summary>
    /// <param name="path">The path of the new form.</param>
    /// <param name="window">True for a window; false for a user control.</param>
    /// <remarks>It includes code-behind if the form is in a project.</remarks>
    public async Task New(string path, bool window)
    {
        path = Path.GetFullPath(path);
        try
        {
            // The dialog may have asked about replacing a file, but a form is more than one.
            if (File.Exists(path) || File.Exists(path + ".cs"))
            {
                _status.Text = $"{Path.GetFileName(path)} is already there. Open it, or choose another name.";
                return;
            }

            var className = ProjectFileOf(path) is { } project ? await NewForm.ClassNameForAsync(project, path) : null;
            if (className is not null)
                Write(path + ".cs", NewForm.CodeBehind(window, className));
            Write(path, NewForm.Xaml(window, className));
            await PrepareAsync(path);
            Open(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _status.Text = $"Could not make {Path.GetFileName(path)}: {e.Message}";
        }
    }

    /// <summary>This method saves what is on screen under another name, and goes on with the new files.</summary>
    /// <param name="path">The path to save under.</param>
    /// <remarks>
    /// The old files are left as they were. The class is renamed to match, because two forms can't
    /// share one.
    /// </remarks>
    public async Task SaveAs(string path)
    {
        if (_document is null || _path is null)
            return;
        path = Path.GetFullPath(path);
        if (path.Equals(_path, StringComparison.OrdinalIgnoreCase))
        {
            Save();
            return;
        }

        ApplyTyping();
        try
        {
            var text = _draft ?? _document.Text;
            var code = _codeText;
            if (ClassName is { } from)
            {
                if (File.Exists(path + ".cs"))
                {
                    _status.Text = $"{Path.GetFileName(path)}.cs is already there. Choose another name.";
                    return;
                }

                var to = ProjectFileOf(path) is { } project ? await NewForm.ClassNameForAsync(project, path)
                    : from[..(from.LastIndexOf('.') + 1)] + Path.GetFileNameWithoutExtension(path);
                text = NewForm.RenameXaml(text, from, to);
                if (code is not null)
                    Write(path + ".cs", NewForm.RenameCode(code, from, to), _codeHasMark);
            }

            SafeFile.Write(path, _document.Encode(text));
            // The work is saved now, under the other name.
            Recovery?.ForgetKept();
            await PrepareAsync(path);
            Open(path);
            _status.Text = $"Saved as {path}";
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _status.Text = $"Could not save as {Path.GetFileName(path)}: {e.Message}";
        }
    }

    /// <summary>This method finds the folder of the nearest project file above a path.</summary>
    /// <param name="path">The path of a file.</param>
    /// <returns>The project's folder, or null if there is none.</returns>
    /// <remarks>It does so whether or not the folder is trusted.</remarks>
    private static DirectoryInfo? ProjectFolderOf(string path)
    {
        var folder = new FileInfo(path).Directory;
        while (folder is not null && folder.GetFiles("*.csproj").Length == 0)
            folder = folder.Parent;
        return folder;
    }

    /// <summary>This method finds the project a path belongs to.</summary>
    /// <param name="path">The path of a file.</param>
    /// <returns>The path of the project file, or null.</returns>
    /// <remarks>It gives one only if there is just one and its folder is trusted.</remarks>
    private static string? ProjectFileOf(string path) =>
        ProjectFolderOf(path) is { } folder && TrustStore.Default.IsTrusted(folder.FullName)
            && folder.GetFiles("*.csproj") is [var only] ? only.FullName : null;

    /// <summary>This method opens the system's dialog over this window.</summary>
    /// <typeparam name="T">The type of what the dialog gives.</typeparam>
    /// <param name="show">Opens the dialog.</param>
    /// <returns>What the dialog gave.</returns>
    private async Task<T> Centered<T>(Func<Task<T>> show)
    {
        using var closed = new CancellationTokenSource();
        var owner = WindowHandle;
        var centering = Task.Run(() => Centering.DialogAsync(owner, closed.Token));
        var result = await show();
        closed.Cancel();
        await centering;
        return result;
    }

    private async Task<string?> ChooseTarget(string title, string name)
    {
        var folder = Path.GetDirectoryName(_path) is { } beside
            ? await StorageProvider.TryGetFolderFromPathAsync(beside)
            : null;
        var file = await Centered(() => StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = title,
            SuggestedFileName = name,
            SuggestedStartLocation = folder,
            DefaultExtension = "axaml",
            FileTypeChoices = [XamlFiles],
        }));
        return file?.TryGetLocalPath();
    }

    private async Task ChooseNew(bool window)
    {
        if (!await MayDiscard())
            return;
        if (await ChooseTarget(window ? "New window" : "New user control", window ? "NewWindow" : "NewControl") is { } path)
            await New(path, window);
    }

    private async Task ChooseSaveAs()
    {
        if (_document is null || _path is null)
            return;
        if (await ChooseTarget("Save as", Path.GetFileNameWithoutExtension(_path)) is { } path)
            await SaveAs(path);
    }

    private static void Write(string path, string text, bool mark = false) =>
        SafeFile.Write(path, [.. mark ? Encoding.UTF8.Preamble : [], .. new UTF8Encoding(false).GetBytes(text)]);
}
