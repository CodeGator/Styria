using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.VisualTree;

namespace Styria.App;

/// <summary>The Project panel: the forms of the open file's project, to go from one to another.</summary>
public sealed partial class MainWindow
{
    private const int MostForms = 500;

    private readonly TreeView _files = new();

    /// <summary>What the panel lists, so that it is only made again when that changes.</summary>
    private string _listed = "";

    private string? _listedRoot;

    /// <summary>The forms the Project panel lists, from the project's folder.</summary>
    public IReadOnlyList<string> ProjectForms =>
        _listed.Split('|').Skip(1).Select(f => f.Replace('\\', '/')).ToList();

    /// <summary>Goes to another of the project's forms, asking first about unsaved changes.</summary>
    /// <param name="path">The path of the form.</param>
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

    /// <summary>
    /// The XAML files of the project the open file belongs to, or without one, those beside it.
    /// </summary>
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
