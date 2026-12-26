using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Path = System.IO.Path;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;

namespace Styria.App;

/// <summary>This class builds the menu, the toolbar, and the status bar.</summary>
public sealed partial class MainWindow
{
    private readonly Button _openButton = new();
    private readonly Button _saveButton = new() { IsEnabled = false };
    private readonly Button _stopButton = new() { IsEnabled = false };
    private readonly Button _preferencesButton = new();
    private readonly MenuItem _saveAsItem = new() { Header = "Save _As…", IsEnabled = false };
    private readonly MenuItem _deleteItem = new() { Header = "_Delete", InputGesture = new KeyGesture(Key.Delete), IsEnabled = false };

    private readonly TextBlock _projectText = new();
    private readonly TextBlock _errorText = new();
    private readonly TextBlock _caretText = new() { MinWidth = 90 };

    private GuideWindow? _guide;

    private Menu BuildMenu()
    {
        var newWindow = Item("_Window…", new KeyGesture(Key.N, KeyModifiers.Control), async () => await ChooseNew(window: true));
        var newControl = Item("_User control…", null, async () => await ChooseNew(window: false));
        var saveAs = new KeyGesture(Key.S, KeyModifiers.Control | KeyModifiers.Shift);
        Bind(saveAs, async () => await ChooseSaveAs());
        _saveAsItem.InputGesture = saveAs;
        _saveAsItem.Click += async (_, _) => await ChooseSaveAs();
        _deleteItem.Click += (_, _) => DeleteSelected();

        var file = Top("_File",
            new MenuItem { Header = "_New", ItemsSource = new[] { newWindow, newControl } },
            Like("_Open…", _openButton, new KeyGesture(Key.O, KeyModifiers.Control)),
            new Separator(),
            Like("_Save", _saveButton, new KeyGesture(Key.S, KeyModifiers.Control)),
            _saveAsItem,
            new Separator(),
            Item("_Preferences…", null, ShowPreferences),
            new Separator(),
            Item("E_xit", null, Close));
        // Undo, redo and delete have their keys handled where an editor can keep them for itself.
        var undo = Like("_Undo", _undoButton, null);
        undo.InputGesture = new KeyGesture(Key.Z, KeyModifiers.Control);
        var redo = Like("_Redo", _redoButton, null);
        redo.InputGesture = new KeyGesture(Key.Y, KeyModifiers.Control);
        var edit = Top("_Edit", [undo, redo, new Separator(), .. ClipboardItems(), _deleteItem]);
        var run = Top("_Run",
            Like("Run _app", _runButton, new KeyGesture(Key.F5)),
            Like("Run _form", _formButton, new KeyGesture(Key.F6)),
            Like("_Stop", _stopButton, new KeyGesture(Key.F5, KeyModifiers.Shift)));
        var help = Top("_Help", Item("User _guide", new KeyGesture(Key.F1), ShowGuide), WithTip(Item("_Welcome tour", null, async () => await StartTour()), "A short walk through the window, on a small example"), Item("Check for _updates...", null, async () => await new UpdateWindow().ShowDialog(this)), new Separator(), Item("_About Styria", null, async () => await new AboutWindow().ShowDialog(this)));
        return new Menu { ItemsSource = new[] { file, edit, ViewMenu(), Top("F_ormat", FormatItems()), run, help } };
    }

    private async void ShowPreferences()
    {
        var preferences = new PreferencesWindow();
        await preferences.ShowDialog(this);
        if (preferences.TourRequested)
            await StartTour();
    }

    /// <summary>This method opens the user guide, or brings it to the front.</summary>
    /// <remarks>The guide stays open beside the work.</remarks>
    private void ShowGuide()
    {
        if (_guide is null)
        {
            _guide = new GuideWindow();
            _guide.Closed += (_, _) => _guide = null;
            _guide.Show(this);
        }

        _guide.Activate();
    }

    private Control BuildToolbar()
    {
        _openButton.Click += async (_, _) => await ChooseFile();
        _saveButton.Click += (_, _) => Save();
        _undoButton.Click += (_, _) => Undo();
        _redoButton.Click += (_, _) => Redo();
        _runButton.Click += (_, _) => Run(formOnly: false);
        _formButton.Click += (_, _) => Run(formOnly: true);
        _stopButton.Click += (_, _) => StopApp();
        _preferencesButton.Click += (_, _) => ShowPreferences();

        Dress(_openButton, "Open", "Open (Ctrl+O)", "M1,3 L6,3 L8,5 L15,5 L15,13 L1,13 Z");
        Dress(_saveButton, "Save", "Save (Ctrl+S)",
            "M2,2 L12,2 L14,4 L14,14 L2,14 Z M5,2 L5,6 L10,6 L10,2 M4,14 L4,9 L12,9 L12,14");
        Dress(_undoButton, "Undo", "Undo (Ctrl+Z)", "M6,3 L3,6 L6,9 M3,6 L10,6 C15,6 15,13 10,13 L7,13");
        Dress(_redoButton, "Redo", "Redo (Ctrl+Y)", "M10,3 L13,6 L10,9 M13,6 L6,6 C1,6 1,13 6,13 L9,13");
        // The run buttons say in their tips what they would run.
        Dress(_runButton, "Run app", null, "M4,2 L14,8 L4,14 Z", Brushes.ForestGreen, filled: true);
        Dress(_formButton, "Run form", null, "M1,2 L15,2 L15,14 L1,14 Z M1,5 L15,5 M6,7 L11,9.5 L6,12 Z",
            Brushes.ForestGreen);
        Dress(_stopButton, "Stop", "Stop (Shift+F5)", "M3,3 L13,3 L13,13 L3,13 Z", Brushes.Firebrick, filled: true);

        Dress(_preferencesButton, "Preferences", "Preferences",
            "M8,5.5 A2.5,2.5 0 1 0 8,10.5 A2.5,2.5 0 1 0 8,5.5 Z M8,3 A5,5 0 1 0 8,13 A5,5 0 1 0 8,3 Z "
            + "M8,1 L8,3 M8,13 L8,15 M1,8 L3,8 M13,8 L15,8 M3,3 L4.5,4.5 M11.5,11.5 L13,13 M13,3 L11.5,4.5 M4.5,11.5 L3,13");

        static Control Gap() => new Border
        {
            Width = 1,
            Margin = new Thickness(6, 4),
            Background = Brushes.Gray,
            Opacity = 0.4,
        };
        return new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 2,
            Margin = new Thickness(8, 2),
            Children =
            {
                _openButton, _saveButton, Gap(), _undoButton, _redoButton, Gap(), _runButton, _formButton, _stopButton, Gap(), _preferencesButton,
            },
        };
    }

    private Control BuildStatusBar()
    {
        var bar = new DockPanel();
        foreach (var part in new[] { _caretText, _errorText, _projectText })
        {
            part.Margin = new Thickness(16, 0, 0, 0);
            part.VerticalAlignment = VerticalAlignment.Center;
            DockPanel.SetDock(part, Avalonia.Controls.Dock.Right);
            bar.Children.Add(part);
        }

        bar.Children.Add(_status);
        _xaml.CaretMoved += ShowCaret;
        _csharp.CaretMoved += ShowCaret;
        return new Border
        {
            BorderBrush = new SolidColorBrush(Colors.Gray, 0.4),
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(8, 4),
            Child = bar,
        };
    }

    private void ShowCaret()
    {
        var editor = _xaml.IsVisible ? _xaml : _code.IsVisible ? _csharp : null;
        _caretText.Text = editor is null ? "" : $"Ln {editor.Caret.Line}, Col {editor.Caret.Column}";
    }

    private static MenuItem WithTip(MenuItem item, string tip)
    {
        ToolTip.SetTip(item, tip);
        return item;
    }

    private static MenuItem Top(string header, params object[] items) => new() { Header = header, ItemsSource = items };

    private void Bind(KeyGesture gesture, Action run) =>
        KeyBindings.Add(new KeyBinding { Gesture = gesture, Command = new Command(run) });

    private MenuItem Item(string header, KeyGesture? gesture, Action run)
    {
        var item = new MenuItem { Header = header, InputGesture = gesture };
        item.Click += (_, _) => run();
        if (gesture is not null)
            Bind(gesture, run);
        return item;
    }

    /// <summary>This method makes a menu item that does what a toolbar button does.</summary>
    /// <param name="header">The words on the menu item.</param>
    /// <param name="button">The toolbar button it follows.</param>
    /// <param name="gesture">The keys that do the same, or null.</param>
    /// <returns>The new menu item.</returns>
    /// <remarks>It is off whenever the button is.</remarks>
    private MenuItem Like(string header, Button button, KeyGesture? gesture)
    {
        var item = Item(header, gesture, () =>
        {
            if (button.IsEnabled)
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        });
        item.Bind(IsEnabledProperty, button.GetObservable(IsEnabledProperty));
        return item;
    }

    private static void Dress(Button button, string name, string? tip, string shape, IBrush? colour = null, bool filled = false)
    {
        var icon = new Avalonia.Controls.Shapes.Path { Data = Geometry.Parse(shape), Width = 16, Height = 16, StrokeThickness = 1.5 };
        if (colour is null)
            icon.Bind(Shape.StrokeProperty, button.GetObservable(TemplatedControl.ForegroundProperty));
        else
            icon.Stroke = colour;
        if (filled)
            icon.Fill = colour;
        button.PropertyChanged += (_, e) =>
        {
            if (e.Property == IsEffectivelyEnabledProperty)
                icon.Opacity = button.IsEffectivelyEnabled ? 1 : 0.35;
        };
        icon.Opacity = button.IsEnabled ? 1 : 0.35;
        button.Content = icon;
        button.Background = Brushes.Transparent;
        button.Padding = new Thickness(8, 6);
        AutomationProperties.SetName(button, name);
        if (tip is not null)
            Explain(button, tip);
    }
}
