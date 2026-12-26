using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Styria.App;

/// <summary>This class fills the Project panel with the forms of the open file's project.</summary>
public sealed partial class MainWindow
{
    private const int MostForms = 500;

    private readonly TreeView _files = new();

    /// <summary>This field holds what the panel lists, so the list is only rebuilt when it changes.</summary>
    private string _listed = "";

    private string? _listedRoot;

    /// <summary>This property lists the forms in the Project panel, from the project's folder.</summary>
    public IReadOnlyList<string> ProjectForms =>
        _listed.Split('|').Skip(1).Select(f => f.Replace('\\', '/')).ToList();

    /// <summary>This method opens another form of the project.</summary>
    /// <param name="path">The path of the form.</param>
    /// <remarks>It asks first about unsaved changes.</remarks>
    public async Task OpenFromProject(string path)
    {
        if (!string.Equals(Path.GetFullPath(path), _path, StringComparison.OrdinalIgnoreCase) && await MayDiscard())
        {
            await PrepareAsync(path);
            Open(path);
        }
    }

    private void SetUpProjectFiles()
    {
        _files.DoubleTapped += async (_, e) =>
        {
            if ((e.Source as Visual)?.FindAncestorOfType<TreeViewItem>(true)?.Tag is string path)
                await OpenFromProject(path);
        };
        _files.KeyDown += async (_, e) =>
        {
            if (e.Key == Key.Enter && _files.SelectedItem is TreeViewItem { Tag: string path })
            {
                e.Handled = true;
                await OpenFromProject(path);
            }
        };
    }

    /// <summary>This method fills the Project panel with the XAML files of the open file's project.</summary>
    /// <remarks>Without a project, it lists the files beside the open file.</remarks>
    private void ShowProjectFiles()
    {
        string? root = null;
        var forms = new List<string>();
        try
        {
            if (_path is not null)
            {
                var project = ProjectFileOf(_path);
                root = Path.GetDirectoryName(project ?? _path)!;
                var options = new EnumerationOptions
                {
                    RecurseSubdirectories = project is not null,
                    MaxRecursionDepth = 12,
                    IgnoreInaccessible = true,
                    AttributesToSkip = FileAttributes.Hidden | FileAttributes.System | FileAttributes.ReparsePoint,
                };
                forms = Directory.EnumerateFiles(root, "*.axaml", options)
                    .Select(file => Path.GetRelativePath(root, file))
                    .Where(file => !file.Split(Path.DirectorySeparatorChar)
                        .Any(part => part is "bin" or "obj" || part.StartsWith('.')))
                    .Take(MostForms)
                    .Order(StringComparer.OrdinalIgnoreCase)
                    .ToList();
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _status.Text = $"Could not list the project's files: {e.Message}";
        }

        var listed = string.Join('|', forms.Prepend(root ?? ""));
        if (listed != _listed)
        {
            _listed = listed;
            _listedRoot = root;
            var folders = new Dictionary<string, TreeViewItem>(StringComparer.OrdinalIgnoreCase);
            var top = new List<TreeViewItem>();

            void Put(string folder, TreeViewItem item)
            {
                if (folder.Length == 0)
                {
                    top.Add(item);
                    return;
                }

                if (!folders.TryGetValue(folder, out var holder))
                {
                    holder = new TreeViewItem { Header = Path.GetFileName(folder), IsExpanded = true };
                    folders[folder] = holder;
                    Put(Path.GetDirectoryName(folder)!, holder);
                }

                holder.Items.Add(item);
            }

            foreach (var form in forms)
            {
                var item = new TreeViewItem { Header = Path.GetFileName(form), Tag = Path.Combine(root!, form) };
                ToolTip.SetTip(item, $"{form}\nDouble-click to open");
                Put(Path.GetDirectoryName(form)!, item);
            }

            _files.ItemsSource = top;
        }

        MarkOpenFile((IEnumerable<object?>?)_files.ItemsSource);
    }

    private void MarkOpenFile(IEnumerable<object?>? items)
    {
        foreach (var item in items?.OfType<TreeViewItem>() ?? [])
        {
            var open = item.Tag is string path && string.Equals(path, _path, StringComparison.OrdinalIgnoreCase);
            item.FontWeight = open ? FontWeight.Bold : FontWeight.Normal;
            if (open)
                _files.SelectedItem = item;
            MarkOpenFile(item.Items);
        }
    }
}
