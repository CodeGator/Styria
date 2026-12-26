using Styria.Model;
using Styria.Preview;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;

namespace Styria.App;

/// <summary>This class shows the design in use, as the user would see it.</summary>
/// <remarks>
/// It is its own copy, which takes clicks and typing, in the theme and at the size chosen. What is
/// typed here never reaches the file.
/// </remarks>
public sealed class PreviewPane : DockPanel
{
    private static readonly (string Name, Size? Size)[] Sizes =
    [
        ("As designed", null),
        ("Phone 390 × 844", new Size(390, 844)),
        ("Tablet 820 × 1180", new Size(820, 1180)),
        ("Laptop 1366 × 768", new Size(1366, 768)),
        ("Desktop 1920 × 1080", new Size(1920, 1080)),
        ("Custom", null),
    ];

    private static readonly (string Name, ThemeVariant? Variant)[] Themes =
        [("As designed", null), ("Light", ThemeVariant.Light), ("Dark", ThemeVariant.Dark)];

    private readonly ComboBox _theme = new() { ItemsSource = Themes.Select(t => t.Name).ToArray(), SelectedIndex = 0 };
    private readonly ComboBox _size = new() { ItemsSource = Sizes.Select(s => s.Name).ToArray(), SelectedIndex = 0 };
    private readonly NumericUpDown _width = Number(800);
    private readonly NumericUpDown _height = Number(600);
    private readonly Button _restart = new() { Content = "Restart" };
    private readonly Border _frame = new()
    {
        ClipToBounds = true,
        BorderBrush = Brushes.Gray,
        BorderThickness = new Thickness(1),
        HorizontalAlignment = HorizontalAlignment.Center,
        VerticalAlignment = VerticalAlignment.Top,
        Margin = new Thickness(24),
    };

    private XamlDocument? _document;
    private ProjectContext? _project;
    private string? _path;
    private string? _built;
    private XamlPreview? _preview;
    private Size _designed;

    /// <summary>This event is raised with something to tell the user.</summary>
    /// <remarks>An example is what a click would run.</remarks>
    public event Action<string>? Told;

    /// <summary>This constructor creates the pane.</summary>
    public PreviewPane()
    {
        var bar = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            Margin = new Thickness(8),
            Children =
            {
                Label("Theme"), _theme, Label("Size"), _size, _width, _height, _restart,
            },
        };
        SetDock(bar, Avalonia.Controls.Dock.Top);
        Children.Add(bar);
        Children.Add(new ScrollViewer
        {
            Content = _frame,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
        });

        _theme.SelectionChanged += (_, _) => Dress();
        _size.SelectionChanged += (_, _) => Dress();
        _width.ValueChanged += (_, _) => Dress();
        _height.ValueChanged += (_, _) => Dress();
        _restart.Click += (_, _) =>
        {
            _built = null;
            if (_document is not null)
                Show(_document, _project, _path);
        };
        AddHandler(Button.ClickEvent, OnClick, RoutingStrategies.Bubble, handledEventsToo: true);
        Dress();
    }

    /// <summary>This method chooses a size for the preview.</summary>
    /// <param name="index">The place of the size in the list.</param>
    public void SelectSize(int index) => _size.SelectedIndex = index;

    /// <summary>This method chooses a theme for the preview.</summary>
    /// <param name="index">The place of the theme in the list.</param>
    public void SelectTheme(int index) => _theme.SelectedIndex = index;

    /// <summary>This method shows a document in the pane.</summary>
    /// <param name="document">The document to show.</param>
    /// <param name="project">The project it belongs to, or null.</param>
    /// <param name="path">The path of the file, or null.</param>
    /// <remarks>If the document has not changed, what was typed is still there.</remarks>
    public void Show(XamlDocument document, ProjectContext? project, string? path)
    {
        (_document, _project, _path) = (document, project, path);
        var key = path + "\n" + document.Text;
        if (key == _built)
            return;
        try
        {
            _preview = XamlPreview.Load(document, project, path);
            _designed = new Size(_preview.Surface.Width, _preview.Surface.Height);
            _built = key;
            Dress();
        }
        catch (Exception e)
        {
            _preview = null;
            _built = null;
            _frame.Child = null;
            CrashLog.Write(e, $"Could not preview {path}");
            Told?.Invoke($"Could not preview: {e.Message}");
        }
    }

    private void Dress()
    {
        var (_, chosen) = Sizes[Math.Max(0, _size.SelectedIndex)];
        var custom = _size.SelectedIndex == Sizes.Length - 1;
        _width.IsVisible = _height.IsVisible = custom;
        if (custom)
            chosen = new Size((double)(_width.Value ?? 800), (double)(_height.Value ?? 600));
        if (_preview is null)
            return;

        // NaN leaves a control to size itself.
        _preview.Surface.Width = chosen?.Width ?? _designed.Width;
        _preview.Surface.Height = chosen?.Height ?? _designed.Height;

        var variant = Themes[Math.Max(0, _theme.SelectedIndex)].Variant;
        _preview.SetTheme(variant);
        if (_frame.Child is ThemeVariantScope { Child: Border old } scope && old.Child == _preview.Root)
        {
            scope.RequestedThemeVariant = variant;
            return;
        }

        if (_frame.Child is ThemeVariantScope { Child: Border previous })
            previous.Child = null;
        var back = new Border { Child = _preview.Root };
        back.Bind(Border.BackgroundProperty, back.GetResourceObservable("SystemRegionBrush"));
        _frame.Child = new ThemeVariantScope { RequestedThemeVariant = variant, Child = back };
    }

    /// <summary>This method says which handler a click would have run.</summary>
    /// <param name="sender">The control that was clicked.</param>
    /// <param name="e">The event data.</param>
    /// <remarks>Handlers are not run in this pane.</remarks>
    private void OnClick(object? sender, RoutedEventArgs e)
    {
        if (_preview is null || _document is null || e.Source is not Control source
            || _preview.ElementOf(source) is not { } id)
            return;
        var element = _document.Elements[id];
        if (element.Attributes.FirstOrDefault(a => a.Name is "Click" or "Command") is { } wired)
            Told?.Invoke($"{wired.Name}: {wired.Value} (not run in the preview).");
    }

    private static TextBlock Label(string text) => new() { Text = text, VerticalAlignment = VerticalAlignment.Center };

    private static NumericUpDown Number(int value) => new()
    {
        Value = value,
        Minimum = 50,
        Maximum = 8000,
        Increment = 10,
        FormatString = "0",
        Width = 130,
    };
}
