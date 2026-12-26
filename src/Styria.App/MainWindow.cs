using System.Diagnostics;
using Styria.Code;
using Styria.Model;
using Styria.Preview;
using Styria.PropertyGrid;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Styria.App;

/// <summary>This class is the main window of the designer.</summary>
/// <remarks>
/// It is split over several files, one for each concern: editing, selection, docking, running, and so on.
/// </remarks>
public sealed partial class MainWindow : Window
{
    private readonly TreeView _tree = new();
    private readonly CodeEditor _xaml = new("XML", 2) { IsVisible = false };
    private readonly CodeEditor _csharp = new("C#", 4);
    private readonly DockPanel _code = new() { IsVisible = false };
    private readonly TabStripItem _xamlTab = new() { Content = "XAML" };
    private readonly TabStripItem _codeTab = new() { Content = "Code", IsVisible = false };
    private readonly TabStrip _views = new();
    private readonly PreviewPane _trial = new() { IsVisible = false };
    private readonly ScrollViewer _designer = new() { HorizontalScrollBarVisibility = ScrollBarVisibility.Auto };
    private Control[] _editing = [];
    private readonly ContentControl _surface = new();
    private readonly Canvas _overlay = new() { Background = Brushes.Transparent };
    private readonly Border _outline = new()
    {
        BorderBrush = Brushes.DodgerBlue,
        BorderThickness = new Thickness(2),
        IsVisible = false,
        IsHitTestVisible = false,
    };
    private readonly PropertyGridView _properties = new() { CanAddOthers = true };
    private readonly PropertyGridView _events = new();

    private readonly TextBlock _status = new()
    {
        VerticalAlignment = VerticalAlignment.Center,
        TextTrimming = TextTrimming.CharacterEllipsis,
    };

    private const int MaxUndo = 100;

    private readonly List<(byte[] Bytes, int? Selected)> _undo = [];
    private readonly List<(byte[] Bytes, int? Selected)> _redo = [];
    private readonly Button _undoButton = new();
    private readonly Button _redoButton = new();

    private readonly Border _mark = new()
    {
        Background = new SolidColorBrush(Colors.DodgerBlue, 0.35),
        BorderBrush = Brushes.DodgerBlue,
        BorderThickness = new Thickness(1),
        IsVisible = false,
        IsHitTestVisible = false,
    };

    private readonly Canvas _treeLayer = new() { IsHitTestVisible = false, ClipToBounds = true };
    private readonly Border _treeMark = new()
    {
        BorderBrush = Brushes.DodgerBlue,
        IsVisible = false,
    };

    /// <summary>This field holds a press that may become a drag.</summary>
    /// <remarks>It is a press on a palette item or on an element.</remarks>
    private (PaletteItem? Item, int? Element, Point Start)? _press;
    private DropTarget? _target;
    private bool _dragging;

    private readonly TextBlock _conflictText = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Border _conflict = new()
    {
        IsVisible = false,
        Background = new SolidColorBrush(Colors.Gold, 0.3),
        Padding = new Thickness(8),
    };

    private readonly TextBlock _trustText = new() { VerticalAlignment = VerticalAlignment.Center, TextWrapping = TextWrapping.Wrap };
    private readonly Border _trust = new()
    {
        IsVisible = false,
        Background = new SolidColorBrush(Colors.OrangeRed, 0.25),
        Padding = new Thickness(8),
    };

    /// <summary>This field holds the folder of the open file's project, until it is trusted.</summary>
    private string? _untrusted;

    private XamlDocument? _document;
    private XamlPreview? _preview;
    private ProjectContext? _project;
    private byte[] _saved = [];
    private string? _path;
    private int? _selected;
    private bool _syncing;

    /// <summary>This property tells whether the open file's project is waiting to be trusted.</summary>
    /// <remarks>Until then, its code is not run.</remarks>
    public bool NeedsTrust => _untrusted is not null;

    private bool Trying => _views.SelectedIndex == 1;

    /// <summary>This constructor creates the window.</summary>
    /// <param name="path">The path of a form to open, or null.</param>
    /// <param name="layoutFile">Where the arrangement of the panels is kept, or null for the usual place.</param>
    public MainWindow(string? path, string? layoutFile = null)
    {
        _layoutFile = layoutFile;
        Width = 1200;
        Height = 760;
        Title = "Styria";
        Icon = AppIcon.Icon;
        _properties.ValueSet += (name, value) => SetOnSelection(name, value);
        _properties.ValueReset += name => SetOnSelection(name, null);
        _events.ValueSet += (name, value) =>
        {
            if (_selected is { } id)
                Handle(id, name, value);
        };
        _events.ValueReset += name =>
        {
            if (_selected is { } id)
                Reset(id, name);
        };
        _events.Activated += name =>
        {
            if (_selected is { } id)
                Activate(id, name);
        };

        var bar = BuildToolbar();
        var statusBar = BuildStatusBar();
        UpdateButtons();

        _overlay.Focusable = true;
        _overlay.Children.Add(_outline);
        _overlay.Children.Add(_mark);
        AddHandles();
        _overlay.ContextMenu = DesignMenu();
        _tree.ContextMenu = DesignMenu();
        _overlay.PointerPressed += OnCanvasPressed;
        _overlay.PointerMoved += (_, e) => Drag(e);
        _overlay.PointerReleased += (_, _) => Drop();
        _overlay.PointerCaptureLost += (_, _) => Dispatcher.UIThread.Post(CancelDrag);
        _overlay.LayoutUpdated += (_, _) => PlaceOutline();
        var canvas = new Grid
        {
            Margin = new Thickness(24),
            HorizontalAlignment = HorizontalAlignment.Center,
            VerticalAlignment = VerticalAlignment.Top,
            Children = { _surface, _overlay },
        };

        _tree.SelectionMode = SelectionMode.Multiple;
        _tree.SelectionChanged += (_, _) => TreeSelectionChanged();

        _treeLayer.Children.Add(_treeMark);
        _tree.AddHandler(PointerPressedEvent, OnTreePressed, handledEventsToo: true);
        _tree.AddHandler(PointerMovedEvent, (_, e) => Drag(e), handledEventsToo: true);
        _tree.AddHandler(PointerReleasedEvent, (_, _) => Drop(), handledEventsToo: true);
        _tree.AddHandler(PointerCaptureLostEvent, (_, _) => Dispatcher.UIThread.Post(CancelDrag), handledEventsToo: true);
        var treePane = new Grid { Children = { _tree, _treeLayer } };

        _designer.Content = canvas;
        _trial.Told += text => _status.Text = text;
        foreach (var view in new[] { "Design", "Preview" })
            _views.Items.Add(new TabStripItem { Content = view });
        _views.Items.Add(_xamlTab);
        _views.Items.Add(_codeTab);
        _views.SelectedIndex = 0;
        SetUpEditors();
        _views.SelectionChanged += (_, _) => ShowView();
        DockPanel.SetDock(_views, Avalonia.Controls.Dock.Top);
        var centre = new DockPanel { Children = { _views, new Panel { Children = { _designer, _trial, _xaml, _code } } } };
        var palettePane = BuildToolbox();
        SetUpProblems();
        // What edits the design is greyed out while it is being tried.
        _editing = [palettePane, treePane, _properties, _events];
        SetUpProjectFiles();
        var body = BuildDock(centre, ("Toolbox", palettePane), ("Project", _files), ("Tree", treePane), ("Properties", _properties),
            ("Events", _events), ("Problems", _problems));
        var menu = BuildMenu();

        var reload = new Button { Content = "Reload from disk" };
        reload.Click += (_, _) => Reload();
        var keep = new Button { Content = "Keep mine" };
        keep.Click += (_, _) => KeepMine();
        DockPanel.SetDock(keep, Avalonia.Controls.Dock.Right);
        DockPanel.SetDock(reload, Avalonia.Controls.Dock.Right);
        keep.Margin = new Thickness(8, 0, 0, 0);
        _conflict.Child = new DockPanel { Children = { keep, reload, _conflictText } };
        var trust = new Button { Content = "Trust this folder", Margin = new Thickness(8, 0, 0, 0) };
        trust.Click += async (_, _) => await TrustFolder();
        DockPanel.SetDock(trust, Avalonia.Controls.Dock.Right);
        _trust.Child = new DockPanel { Children = { trust, _trustText } };
        // Coming back from an editor is when the file is likely to have changed.
        Activated += (_, _) =>
        {
            CheckDisk();
            ShowProjectFiles();
        };

        DockPanel.SetDock(menu, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(bar, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(statusBar, Avalonia.Controls.Dock.Bottom);
        DockPanel.SetDock(_conflict, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(_trust, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(_lost, Avalonia.Controls.Dock.Top);
        Content = new Grid
        {
            Children = { new DockPanel { Children = { menu, bar, statusBar, _trust, _conflict, _lost, body } }, _tour },
        };
        _menuBar = menu;
        _toolbar = bar;

        if (path is not null)
            Open(path);
        else
            _status.Text = "Open an .axaml file. Drawing one runs its project's code once you trust the project, so trust only projects you know.";
        SetUpRecovery();
        SetUpTour();
        SetUpUpdate();
    }

    /// <summary>This method opens a form, asking first about unsaved changes.</summary>
    /// <param name="path">The path of the form.</param>
    public void Open(string path)
    {
        try
        {
            if (new FileInfo(path).Length > XamlDocument.MaxBytes)
                throw new InvalidDataException("The file is too large.");
            var bytes = File.ReadAllBytes(path);
            // Only a trusted project's code is loaded; any other is drawn as plain XAML.
            var home = ProjectFolderOf(path);
            _untrusted = home is not null && !TrustStore.Default.IsTrusted(home.FullName) ? home.FullName : null;
            var project = _untrusted is null ? ProjectContext.FindFor(path) : null;
            XamlDocument document;
            XamlPreview preview;
            (Exception Why, string Text)? broken = null;
            try
            {
                document = XamlDocument.FromBytes(bytes);
                preview = XamlPreview.Load(document, project, path);
            }
            catch (Exception e)
            {
                // Open it all the same, to be mended in the XAML editor.
                (document, var text) = XamlDocument.Unloadable(bytes);
                preview = XamlPreview.Load(document, project, path);
                broken = (e, text);
            }

            _project = project;
            _undo.Clear();
            _redo.Clear();
            _xamlTimer.Stop();
            _codeTimer.Stop();
            _draft = null;
            _typing = false;
            _codeText = null;
            _codeSaved = [];
            ForgetCodeHelp();
            _buildXaml = [];
            _buildCode = [];
            _buildElsewhere = [];
            _known.Clear();
            _ignored.Clear();
            _class = null;
            Show(document, preview, null);
            ShowProjectTools();
            _path = Path.GetFullPath(path);
            if (Trying)
                _trial.Show(document, project, _path);
            _path = Path.GetFullPath(path);
            _saved = bytes;
            ShowProjectFiles();
            _status.Text = _path;
            _projectText.Text = _project?.Assembly.GetName().Name ?? "No project";
            if (_project?.Warning is { } warned)
                _status.Text += " — " + warned;
            if (_project?.Outdated == true)
                _status.Text += " — built again since it was loaded; restart to use the new build.";
            _conflict.IsVisible = false;
            _trust.IsVisible = _untrusted is not null;
            if (_untrusted is not null)
                _trustText.Text = $"{Path.GetFileName(_untrusted)} is not a project you have trusted, so its code is not run: "
                    + "controls of its own are not drawn, and it is not built. Trust it only if you know where it came from.";
            ShowXamlError([]);
            _xaml.SetText(document.Text, fresh: true);
            _csharp.SetText("", fresh: true);
            CheckCode();
            if (broken is { } wrong)
            {
                // Nothing to undo back to: the stand-in was never the file's.
                _typing = true;
                _draft = wrong.Text;
                _xaml.SetText(wrong.Text, fresh: true);
                _views.SelectedIndex = 2;
                ShowXamlError([Locate(wrong.Why, wrong.Text)]);
                _status.Text = "The XAML has an error. Fix it to see the design.";
            }

            ShowTitle();
            UpdateButtons();
            LookForBackup();
        }
        catch (Exception e)
        {
            // The loader throws many kinds of exception for XAML it can't make.
            CrashLog.Write(e, $"Could not open {path}");
            _status.Text = $"Could not open {Path.GetFileName(path)}: {e.Message}";
        }
    }

    /// <summary>This method trusts the open file's project, so it can be built and run.</summary>
    /// <remarks>It then opens the file again, with the project.</remarks>
    public async Task TrustFolder()
    {
        if (_untrusted is not { } folder || _path is null)
            return;
        if (Dirty)
        {
            _status.Text = "Save or undo your changes first, then trust this folder.";
            return;
        }

        var path = _path;
        try
        {
            TrustStore.Default.Trust(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Trusted for this run all the same.
            await PrepareAsync(path);
            Open(path);
            _status.Text = $"Trusted until Styria closes; the list could not be saved: {e.Message}";
            return;
        }

        await PrepareAsync(path);
        Open(path);
    }

    /// <summary>This method changes a property of an element.</summary>
    /// <param name="id">The id of the element.</param>
    /// <param name="name">The name of the property.</param>
    /// <param name="value">The new value.</param>
    public void Change(int id, string name, string value) =>
        Edit($"Changed {name}", copy =>
        {
            copy.SetAttribute(id, name, value);
            return id;
        });

    /// <summary>This method takes a property off an element, so it has its usual value.</summary>
    /// <param name="id">The id of the element.</param>
    /// <param name="name">The name of the property.</param>
    public void Reset(int id, string name) =>
        Edit($"Reset {name}", copy =>
        {
            copy.RemoveAttribute(id, name);
            return id;
        });

    /// <summary>This method adds a control to the design.</summary>
    /// <param name="item">The control to add.</param>
    public void Add(PaletteItem item)
    {
        if (_document is null)
            return;
        if (XamlPreview.PlaceFor(_document, _selected) is not { } place)
        {
            _status.Text = "There is nowhere to put it: this file has no panel or empty box.";
            return;
        }

        Edit($"Added {item.Name}",
            copy => copy.Insert(place.ParentId, XamlPreview.Written(copy, item), place.AfterId));
    }

    /// <summary>This method deletes the selected controls.</summary>
    public void DeleteSelected()
    {
        if (_document is null)
            return;
        var tops = Tops();
        if (tops.Count == 0)
            return;
        var parent = _document.Elements[tops[0]].ParentId;
        Edit(tops.Count == 1 ? $"Deleted {_document.Elements[tops[0]].Name}" : $"Deleted {tops.Count} controls", copy =>
        {
            // From the end, so that those still to go keep their ids.
            foreach (var id in Enumerable.Reverse(tops))
                copy.Delete(id);
            return parent;
        });
    }

    /// <summary>This method takes back the last change.</summary>
    public void Undo() => Step(_undo, _redo, "Undone");

    /// <summary>This method makes again the change that was taken back.</summary>
    public void Redo() => Step(_redo, _undo, "Redone");

    /// <summary>This method selects an element, or nothing.</summary>
    /// <param name="id">The id of the element, or null.</param>
    public void Select(int? id)
    {
        Choose(id, [], syncTree: true);
    }

    /// <summary>This method shows the chosen view: the design, the XAML, or the code.</summary>
    public void ShowView()
    {
        CancelDrag();
        ApplyTyping();
        _designer.IsVisible = _views.SelectedIndex == 0;
        _trial.IsVisible = Trying;
        _xaml.IsVisible = _views.SelectedIndex == 2;
        if (_code.IsVisible && _views.SelectedIndex != 3)
        {
            // Leaving the code is when it is worth seeing what it now has.
            ScanCode();
            ShowMissing();
            ShowProperties();
        }

        _code.IsVisible = _views.SelectedIndex == 3;
        // The XAML may have changed what the code can refer to.
        if (_code.IsVisible)
            MarkCodeErrors();
        EnablePanes();
        if (Trying && _document is not null)
            _trial.Show(_document, _project, _path);
        if (_xaml.IsVisible)
            ShowXaml();
        if (_code.IsVisible)
            ShowCode();
        ShowCaret();
    }

    // Keys are handled here, after the focused control, so that a text box keeps its own.
    /// <summary>This method answers the keys pressed in the window.</summary>
    /// <param name="e">The event data.</param>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape && (_press is not null || _sizing is not null))
        {
            CancelDrag();
            e.Handled = true;
            return;
        }

        // Nor are the Project panel's keys about the control selected on the design.
        if (e.Source is Visual from && (from == _files || _files.IsVisualAncestorOf(from)))
            return;
        if (e.Handled || e.Source is TextBox || Trying || _code.IsVisible
            || (e.Source as Visual)?.FindAncestorOfType<AvaloniaEdit.TextEditor>(true) is not null)
            return;
        if (ClipboardKey(e))
        {
        }
        else if (e.Key == Key.Delete)
            DeleteSelected();
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Z)
            Undo();
        else if (e.KeyModifiers == KeyModifiers.Control && e.Key == Key.Y)
            Redo();
        else
            return;
        e.Handled = true;
    }

    /// <summary>This method puts the open file's name in the title.</summary>
    /// <remarks>A dot shows while the file has unsaved changes.</remarks>
    private void ShowTitle() =>
        Title = _path is null ? "Styria" : $"{(Dirty ? "● " : "")}{Path.GetFileName(_path)} - Styria";

    /// <summary>This method reads the file again if it has changed on disk.</summary>
    /// <returns>The bytes, or null if the file is not there or has not changed.</returns>
    /// <remarks>It compares what is there with what was last read or written.</remarks>
    private byte[]? ChangedOnDisk()
    {
        if (_path is null || !File.Exists(_path))
            return null;
        if (new FileInfo(_path).Length > XamlDocument.MaxBytes)
            throw new InvalidDataException("The file has become too large.");
        var bytes = DiskFile.Read(_path, _saved);
        return ReferenceEquals(bytes, _saved) ? null : bytes;
    }

    private void Ask(string question)
    {
        _conflictText.Text = question;
        _conflict.IsVisible = true;
    }

    private async Task ChooseFile()
    {
        if (!await MayDiscard())
            return;
        // Start beside the file that is open; with none, where the system would.
        var folder = Path.GetDirectoryName(_path) is { } beside
            ? await StorageProvider.TryGetFolderFromPathAsync(beside)
            : null;
        var files = await Centered(() => StorageProvider.OpenFilePickerAsync(new FilePickerOpenOptions
        {
            SuggestedStartLocation = folder,
            FileTypeFilter = [XamlFiles],
        }));
        if (files.Count > 0 && files[0].TryGetLocalPath() is { } path)
        {
            await PrepareAsync(path);
            Open(path);
        }
    }

    /// <summary>This method asks MSBuild where a trusted project's assembly is, before the file opens.</summary>
    /// <param name="path">The path of the file.</param>
    /// <remarks>
    /// That way opening the file does not hold the window up. Open reports anything wrong with the
    /// project.
    /// </remarks>
    private static async Task PrepareAsync(string path)
    {
        try
        {
            if (ProjectFolderOf(path) is { } folder && TrustStore.Default.IsTrusted(folder.FullName))
                await ProjectContext.PrepareAsync(path);
        }
        catch (Exception e) when (e is InvalidDataException or IOException or UnauthorizedAccessException
            or System.ComponentModel.Win32Exception or OperationCanceledException)
        {
        }
    }

    /// <summary>This method makes an edit on a copy, keeping it only if it can be drawn.</summary>
    /// <param name="done">What the edit is called, for undo.</param>
    /// <param name="edit">Makes the change, giving the id to select afterward, or null.</param>
    private void Edit(string done, Func<XamlDocument, int?> edit)
    {
        if (_document is null || Blocked())
            return;
        _typing = false;
        try
        {
            var before = _document.ToBytes();
            var copy = XamlDocument.FromBytes(before);
            var selected = edit(copy);
            if (copy.Text == _document.Text)
                return;
            var preview = XamlPreview.Load(copy, _project, _path);
            _undo.Add((before, _selected));
            if (_undo.Count > MaxUndo)
                _undo.RemoveAt(0);
            _redo.Clear();
            ForgetXamlBuildErrors();
            Show(copy, preview, selected);
            _status.Text = $"{done}. Not saved.";
        }
        catch (Exception e)
        {
            CrashLog.Write(e, "An edit failed and was not applied");
            _status.Text = $"Nothing was changed: {e.Message}";
            ShowProperties();
        }
    }

    private void Step(List<(byte[] Bytes, int? Selected)> from, List<(byte[] Bytes, int? Selected)> to, string done)
    {
        if (_document is null || Blocked() || from.Count == 0)
            return;
        _typing = false;
        try
        {
            var (bytes, selected) = from[^1];
            var document = XamlDocument.FromBytes(bytes);
            var preview = XamlPreview.Load(document, _project, _path);
            from.RemoveAt(from.Count - 1);
            to.Add((_document.ToBytes(), _selected));
            ForgetXamlBuildErrors();
            Show(document, preview, selected);
            _status.Text = Dirty ? $"{done}. Not saved." : $"{done}. Same as the saved file.";
        }
        catch (Exception e)
        {
            CrashLog.Write(e, "Undo or redo failed");
            _status.Text = $"Could not go back: {e.Message}";
        }
    }

    private void UpdateButtons()
    {
        UpdateRunButtons();
        _undoButton.IsEnabled = !Trying && _draft is null && _undo.Count > 0;
        _redoButton.IsEnabled = !Trying && _draft is null && _redo.Count > 0;
        _deleteItem.IsEnabled = !Trying && _draft is null && _selected is { } id && _document?.Elements[id].ParentId is not null;
        _saveButton.IsEnabled = _saveAsItem.IsEnabled = _document is not null;
        UpdateClipboardItems();
        ShowProblems();
    }

    private void Show(XamlDocument document, XamlPreview preview, int? selected)
    {
        _document = document;
        _preview = preview;
        _surface.Content = preview.Root;

        var items = new List<TreeViewItem>();
        foreach (var element in document.Elements)
        {
            var item = new TreeViewItem { Header = element.Name, Tag = element.Id, IsExpanded = true };
            items.Add(item);
            if (element.ParentId is { } parent)
                items[parent].Items.Add(item);
        }

        _syncing = true;
        _tree.ItemsSource = items.Take(1).ToList();
        _syncing = false;
        Select(selected);
        ShowTitle();
        ShowMissing();
    }

    private void OnCanvasPressed(object? sender, PointerPressedEventArgs e)
    {
        _overlay.Focus();
        _dragging = false;
        if (_preview is null || _document is null)
            return;
        var hit = _preview.HitTest(e.GetPosition(_preview.Root))?.ElementId;
        var left = e.GetCurrentPoint(_overlay).Properties.IsLeftButtonPressed;
        if (left && (e.KeyModifiers & (KeyModifiers.Control | KeyModifiers.Shift)) != 0 && hit is { } added)
        {
            _press = null;
            Toggle(added);
            return;
        }

        // Dragging inside the selected panel moves the panel; a plain click selects what is under it.
        var dragged = hit;
        for (var step = hit; step is { } id; step = _document.Elements[id].ParentId)
        {
            if (IsSelected(id) && _document.Elements[id].ParentId is not null)
                dragged = id;
        }

        // A double-click is about what is under it, not the panel being dragged by it.
        if (e.ClickCount == 2 && e.GetCurrentPoint(_overlay).Properties.IsLeftButtonPressed && hit is { } twice)
        {
            _press = null;
            e.Handled = true;
            Select(twice);
            if (XamlPreview.DefaultEvent(_document, twice) is { } usual)
                Activate(twice, usual);
            return;
        }

        // Pressing one of several keeps them all, to be dragged or given a command; a click that
        // goes nowhere then selects just what was clicked.
        if (_others.Count > 0 && dragged is { } one && IsSelected(one))
        {
            Lead(one);
            _clicked = left ? hit : null;
        }
        else
        {
            Select(hit);
        }

        if (dragged is { } element && _document.Elements[element].ParentId is not null
            && e.GetCurrentPoint(_overlay).Properties.IsLeftButtonPressed)
            _press = (null, element, At(e, this));
    }

    private void Drag(PointerEventArgs e)
    {
        if (_press is not { } press || _preview is null || _document is null)
            return;
        var moved = At(e, this) - press.Start;
        if (!_dragging && Math.Abs(moved.X) < 5 && Math.Abs(moved.Y) < 5)
            return;
        if (!_dragging && press.Element is { } grabbed && !IsSelected(grabbed))
            Select(grabbed);
        _dragging = true;

        _mark.IsVisible = false;
        _treeMark.IsVisible = false;
        _target = null;
        _moveBy = null;
        ShowGuides([]);
        if (press.Element is { } shaped && MovesFreely(e, shaped, press.Start))
            return;
        PlaceOutline();
        // Several can be moved about, but not yet taken together to another place.
        if (press.Element is not null && _others.Count > 0)
            return;
        var inTree = At(e, _tree);
        if (_tree.IsEffectivelyVisible && new Rect(_tree.Bounds.Size).Contains(inTree))
            OverTree(e, inTree, press.Element);
        else if (_designer.IsVisible && new Rect(_designer.Bounds.Size).Contains(At(e, _designer)))
            OverCanvas(e, press.Element);

        var what = press.Item?.Name ?? _document.Elements[press.Element!.Value].Name;
        _status.Text = _target is { } over
            ? $"Drop {what} into {_document.Elements[over.ParentId].Name}. Esc cancels."
            : $"{what} can't go there.";
    }

    private void OverCanvas(PointerEventArgs e, int? dragged)
    {
        _target = _preview!.DropAt(_document!, At(e, _preview.Root), dragged);
        if (_target is not { } target || _preview.Root.TranslatePoint(target.Mark.TopLeft, _overlay) is not { } at)
            return;
        Place(_mark, new Rect(at, target.Mark.Size));
    }

    private void OverTree(PointerEventArgs e, Point pointer, int? dragged)
    {
        // Near the top or bottom, scroll so that rows out of sight can be reached.
        if (_tree.GetVisualDescendants().OfType<ScrollViewer>().FirstOrDefault() is { } scroller)
        {
            var step = pointer.Y < 20 ? -10 : pointer.Y > _tree.Bounds.Height - 20 ? 10 : 0;
            if (step != 0)
                scroller.Offset = scroller.Offset.WithY(Math.Max(0, scroller.Offset.Y + step));
        }

        foreach (var item in _tree.GetVisualDescendants().OfType<TreeViewItem>())
        {
            // An item's own row; the rest of its bounds is its children.
            var row = item.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => c.Name == "PART_LayoutRoot");
            if (row is null || item.Tag is not int id)
                continue;
            var at = At(e, row);
            if (at.Y < 0 || at.Y >= row.Bounds.Height)
                continue;

            if (XamlPreview.TreeDrop(_document!, id, at.Y / row.Bounds.Height, dragged) is not { } drop
                || row.TranslatePoint(default, _treeLayer) is not { } corner)
                return;
            _target = new DropTarget(drop.ParentId, drop.Index, default);
            var box = new Rect(corner, row.Bounds.Size);
            _treeMark.BorderThickness = new Thickness(drop.Zone == TreeZone.Into ? 2 : 0);
            _treeMark.Background = drop.Zone == TreeZone.Into ? null : Brushes.DodgerBlue;
            if (drop.Zone != TreeZone.Into)
            {
                // Indented like the row, or like its children if it goes in as the first.
                var indent = item.Level * 16 + (drop.ParentId == id ? 16 : 0);
                var y = drop.Zone == TreeZone.Before ? box.Top : box.Bottom;
                box = new Rect(box.Left + indent, y - 1.5, Math.Max(0, box.Width - indent), 3);
            }

            Place(_treeMark, box);
            return;
        }
    }

    private static void Place(Border mark, Rect box)
    {
        Canvas.SetLeft(mark, box.X);
        Canvas.SetTop(mark, box.Y);
        mark.Width = box.Width;
        mark.Height = box.Height;
        mark.IsVisible = true;
    }

    private void OnTreePressed(object? sender, PointerPressedEventArgs e)
    {
        _dragging = false;
        if (_document is null || e.Source is not Visual source
            || !e.GetCurrentPoint(_tree).Properties.IsLeftButtonPressed)
            return;
        // The arrow that opens and closes a row is not a handle.
        var path = source.GetSelfAndVisualAncestors().ToList();
        if (path.OfType<ToggleButton>().Any())
            return;
        if (path.OfType<TreeViewItem>().FirstOrDefault()?.Tag is int id && _document.Elements[id].ParentId is not null)
            _press = (null, id, At(e, this));
    }

    private void Drop()
    {
        var (press, target, dragging, moveBy, clicked) = (_press, _target, _dragging, _moveBy, _clicked);
        CancelDrag();
        if (!dragging && press is not null && clicked is { } only)
        {
            Select(only);
            return;
        }

        if (dragging && moveBy is { } by && press is { Element: { } moved } && _preview is { } preview)
        {
            var start = this.TranslatePoint(press.Value.Start, preview.Root);
            var parent = _document!.Elements[moved].ParentId;
            var moving = Tops().Where(id => preview.IsFreelyPlaced(_document, id)).DefaultIfEmpty(moved).ToList();
            EditSelected("Moved", copy =>
            {
                // A drag over to another cell takes only what was in the same grid.
                foreach (var id in moving)
                    preview.Move(copy, id, by, _document.Elements[id].ParentId == parent ? start : null);
            });
            return;
        }

        if (!dragging || press is not { } from || target is null)
            return;
        if (from.Item is { } item)
            Edit($"Added {item.Name}", copy => copy.InsertAt(target.ParentId, target.Index, XamlPreview.Written(copy, item)));
        else if (from.Element is { } element)
            Edit("Moved", copy => copy.Move(element, target.ParentId, target.Index));
    }

    private void CancelDrag()
    {
        if (_dragging && _press is not null)
            _status.Text = "";
        _press = null;
        _target = null;
        _moveBy = null;
        _clicked = null;
        _sizing = null;
        ShowGuides([]);
        _mark.IsVisible = false;
        _treeMark.IsVisible = false;
        PlaceOutline();
    }

    private void Choose(int? id, IEnumerable<int> others, bool syncTree)
    {
        _selected = id;
        var more = others.ToList();
        _others.Clear();
        _others.AddRange(more);
        if (syncTree)
        {
            _syncing = true;
            _tree.SelectedItem = id is { } wanted ? Find((IEnumerable<object?>?)_tree.ItemsSource, wanted) : null;
            foreach (var other in more)
            {
                if (Find((IEnumerable<object?>?)_tree.ItemsSource, other) is { } item)
                    _tree.SelectedItems.Add(item);
            }

            _syncing = false;
        }

        ShowProperties();
        LightTool();
        PlaceOutline();
        UpdateButtons();
        // Only while it can be seen: it has to be laid out to scroll to the selection.
        if (_xaml.IsVisible)
            ShowXaml();
        if (_code.IsVisible)
            ShowCode();
    }

    private static TreeViewItem? Find(IEnumerable<object?>? items, int id) =>
        items?.OfType<TreeViewItem>()
            .Select(item => item.Tag is int tag && tag == id ? item : Find(item.Items, id))
            .FirstOrDefault(found => found is not null);

    private void PlaceOutline()
    {
        // While it is being shaped, the outline shows where it would be.
        if (_sizing is not null || _moveBy is not null)
            return;
        var box = OutlineBox();
        _outline.IsVisible = box is not null;
        if (box is { } found)
            Place(_outline, found);
        PlaceHandles(box);
        PlaceOthers(default);
    }

    private List<GridProperty> EventLines(int id)
    {
        var written = _document!.Elements[id].Attributes.ToDictionary(a => a.Name, a => a.Value);
        CodeBehind? code = null;
        try
        {
            code = ReadCode();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            _status.Text = e.Message;
        }

        string[] common = ["Click", "TextChanged", "SelectionChanged", "IsCheckedChanged", "ValueChanged",
            "Loaded", "Tapped", "DoubleTapped", "KeyDown", "GotFocus", "LostFocus"];
        return XamlPreview.EventsOf(_document, id)
            .OrderBy(e => common.Contains(e.Name) ? 0 : 1)
            .Select(e => new GridProperty(e.Name, common.Contains(e.Name) ? "Common" : "Other", GridEditor.Handler,
                _class?.HandlersFor(e.ArgsTypes) ?? code?.HandlersFor(e.ArgsTypes) ?? [],
                written.GetValueOrDefault(e.Name), null, e.ArgsType, e.Description))
            .ToList();
    }

    private void ShowProperties()
    {
        if (_document is null || _preview is null || _selected is not { } id)
        {
            _properties.Show("", null, []);
            _events.Show("", null, []);
            return;
        }

        var element = _document.Elements[id];
        _events.Show(element.Name, (id, true), EventLines(id));
        var events = XamlPreview.EventsOf(_document, id).Select(e => e.Name).ToHashSet();
        var known = _preview.PropertiesOf(_document, id);
        var written = element.Attributes.Where(a => !a.IsNamespaceDeclaration).ToDictionary(a => a.Name, a => a.Value);
        var lines = known.Select(p => new GridProperty(p.Name, p.Group, Enum.Parse<GridEditor>(p.Editor.ToString()),
            p.Choices, written.GetValueOrDefault(p.Name), p.Current, p.TypeName, p.Description));
        // What the file says that isn't a property of the control, such as an event handler.
        var others = written.Where(w => known.All(p => p.Name != w.Key) && !events.Contains(w.Key))
            .Select(w => new GridProperty(w.Key, "In the file", GridEditor.Text, [], w.Value, null));
        _properties.Show(_others.Count > 0 ? $"{_others.Count + 1} controls" : element.Name, (id, false), [.. others, .. lines]);
    }

    private sealed class Command(Action run) : System.Windows.Input.ICommand
    {
        public event EventHandler? CanExecuteChanged { add { } remove { } }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter) => run();
    }
}
