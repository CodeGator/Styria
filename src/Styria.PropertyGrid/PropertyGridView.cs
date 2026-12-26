using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;

namespace Styria.PropertyGrid;

/// <summary>This class shows names on the left and editors on the right.</summary>
/// <remarks>
/// It only knows the lines it is given. An edit or a reset is raised for its owner to carry out, which
/// then shows the new lines.
/// </remarks>
public sealed class PropertyGridView : DockPanel
{
    private readonly TextBlock _title = new() { FontWeight = FontWeight.Bold, VerticalAlignment = VerticalAlignment.Center };
    private readonly ToggleButton _alphabetical = new() { Content = "A–Z", Padding = new Thickness(8, 2) };
    private readonly TextBox _search = new() { PlaceholderText = "Search" };
    private readonly StackPanel _rows = new();
    private readonly ScrollViewer _scroller;
    private readonly TextBlock _helpName = new() { FontWeight = FontWeight.Bold, TextWrapping = TextWrapping.Wrap };
    private readonly TextBlock _helpText = new() { TextWrapping = TextWrapping.Wrap };
    private readonly HashSet<string> _folded = [];
    private readonly List<ColumnDefinition> _nameColumns = [];

    private IReadOnlyList<GridProperty> _properties = [];
    private object? _key;
    private double _nameWidth = 150;

    /// <summary>This event is raised when a value is entered for a property.</summary>
    public event Action<string, string>? ValueSet;

    /// <summary>This event is raised when a property is to go back to not being set.</summary>
    public event Action<string>? ValueReset;

    /// <summary>This event is raised when a line is double-clicked.</summary>
    /// <remarks>It applies where its editor is the handler editor.</remarks>
    public event Action<string>? Activated;

    /// <summary>This property tells whether a box at the foot accepts unlisted properties.</summary>
    /// <remarks>The user types the name of a property that isn't listed.</remarks>
    public bool CanAddOthers { get; set; }

    /// <summary>This constructor creates the grid.</summary>
    public PropertyGridView()
    {
        // A grid wants more lines on screen than the theme's usual sizes give.
        Styles.Add(new Style(x => x.OfType<TextBox>()) { Setters = { new Setter(MinHeightProperty, 24d), new Setter(TextBox.PaddingProperty, new Thickness(6, 2)) } });
        Styles.Add(new Style(x => x.OfType<ComboBox>()) { Setters = { new Setter(MinHeightProperty, 24d), new Setter(ComboBox.PaddingProperty, new Thickness(6, 0)) } });
        Styles.Add(new Style(x => x.OfType<CheckBox>()) { Setters = { new Setter(MinHeightProperty, 24d) } });

        var top = new DockPanel { Children = { _alphabetical, _title } };
        SetDock(_alphabetical, Avalonia.Controls.Dock.Right);
        var head = new StackPanel { Spacing = 4, Margin = new Thickness(8), Children = { top, _search } };
        SetDock(head, Avalonia.Controls.Dock.Top);

        var help = new Border
        {
            BorderBrush = Brushes.LightGray,
            BorderThickness = new Thickness(0, 1, 0, 0),
            Padding = new Thickness(8),
            Height = 110,
            Child = new ScrollViewer { Content = new StackPanel { Spacing = 4, Children = { _helpName, _helpText } } },
        };
        SetDock(help, Avalonia.Controls.Dock.Bottom);

        _scroller = new ScrollViewer { Content = _rows };
        Children.Add(head);
        Children.Add(help);
        Children.Add(_scroller);
        _search.TextChanged += (_, _) => Fill();
        _alphabetical.IsCheckedChanged += (_, _) => Fill();
    }

    /// <summary>This method shows an object's lines.</summary>
    /// <param name="title">What they belong to.</param>
    /// <param name="key">Identifies it: showing the same one again keeps the scroll position.</param>
    /// <param name="properties">The lines.</param>
    public void Show(string title, object? key, IReadOnlyList<GridProperty> properties)
    {
        var offset = Equals(key, _key) ? _scroller.Offset : default;
        if (!Equals(key, _key))
            Describe(null);
        (_title.Text, _key, _properties) = (title, key, properties);
        Fill();
        Dispatcher.UIThread.Post(() => _scroller.Offset = offset, DispatcherPriority.Loaded);
    }

    private void Fill()
    {
        _rows.Children.Clear();
        _nameColumns.Clear();
        _search.IsVisible = _alphabetical.IsVisible = _key is not null;
        if (_key is null)
            return;

        var wanted = _search.Text?.Trim() ?? "";
        var shown = _properties.Where(p => p.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)).ToList();
        if (_alphabetical.IsChecked == true)
        {
            foreach (var property in shown.OrderBy(p => p.Name, StringComparer.OrdinalIgnoreCase))
                _rows.Children.Add(Row(property));
        }
        else
        {
            // Categories in the order they first appear.
            foreach (var category in shown.GroupBy(p => p.Category))
            {
                // While searching, a folded category would hide what was found.
                var folded = wanted.Length == 0 && _folded.Contains(category.Key);
                _rows.Children.Add(Heading(category.Key, folded));
                if (!folded)
                    _rows.Children.AddRange(category.Select(Row));
            }
        }

        if (CanAddOthers && wanted.Length == 0)
            _rows.Children.Add(Others());
    }

    private Button Heading(string category, bool folded)
    {
        var heading = new Button
        {
            Content = (folded ? "▸ " : "▾ ") + category,
            HorizontalAlignment = HorizontalAlignment.Stretch,
            FontWeight = FontWeight.SemiBold,
            Padding = new Thickness(6, 3),
            CornerRadius = default,
        };
        heading.Click += (_, _) =>
        {
            if (!_folded.Remove(category))
                _folded.Add(category);
            Later(Fill);
        };
        return heading;
    }

    private Control Row(GridProperty property)
    {
        var name = new TextBlock
        {
            Text = property.Name,
            // Bold marks what has been set.
            FontWeight = property.Written is null ? FontWeight.Normal : FontWeight.Bold,
            TextTrimming = TextTrimming.CharacterEllipsis,
            VerticalAlignment = VerticalAlignment.Center,
        };
        var reset = new MenuItem { Header = "Reset", IsEnabled = property.Written is not null };
        reset.Click += (_, _) => Later(() => ValueReset?.Invoke(property.Name));
        var label = new Border
        {
            Child = name,
            Background = Brushes.Transparent,
            Padding = new Thickness(8, 0, 4, 0),
            ContextMenu = new ContextMenu { Items = { reset } },
        };
        ToolTip.SetTip(label, property.Name);

        var divider = new Thumb
        {
            Cursor = new Cursor(StandardCursorType.SizeWestEast),
            Template = new Avalonia.Controls.Templates.FuncControlTemplate<Thumb>((_, _) =>
                new Border { Background = Brushes.Transparent, Child = new Border { Width = 1, Background = Brushes.LightGray } }),
        };
        divider.DragDelta += (_, e) =>
        {
            _nameWidth = Math.Clamp(_nameWidth + e.Vector.X, 60, Math.Max(60, Bounds.Width - 100));
            foreach (var column in _nameColumns)
                column.Width = new GridLength(_nameWidth);
        };

        var editor = Editor(property);
        editor.Margin = new Thickness(0, 1, 8, 1);
        var row = new Grid { MinHeight = 26 };
        var first = new ColumnDefinition(_nameWidth, GridUnitType.Pixel);
        _nameColumns.Add(first);
        row.ColumnDefinitions.Add(first);
        row.ColumnDefinitions.Add(new ColumnDefinition(7, GridUnitType.Pixel));
        row.ColumnDefinitions.Add(new ColumnDefinition(1, GridUnitType.Star));
        Grid.SetColumn(divider, 1);
        Grid.SetColumn(editor, 2);
        row.Children.AddRange([label, divider, editor]);

        row.AddHandler(PointerPressedEvent, (_, _) => Describe(property), RoutingStrategies.Tunnel);
        row.GotFocus += (_, _) => Describe(property);
        if (property.Editor == GridEditor.Handler)
            row.AddHandler(DoubleTappedEvent, (_, _) => Later(() => Activated?.Invoke(property.Name)), RoutingStrategies.Bubble, true);
        return row;
    }

    private void Describe(GridProperty? property)
    {
        _helpName.Text = property is null ? "" : $"{property.Name}  {property.TypeName}".TrimEnd();
        _helpText.Text = property is null
            ? "Select a property to see what it does. Right-click its name to reset it."
            : property.Description ?? "No description available.";
    }

    private Control Editor(GridProperty property)
    {
        // A binding or resource, {like this}, can only be edited as text.
        if (property.Written?.StartsWith('{') == true)
            return Text(property);
        return property.Editor switch
        {
            GridEditor.TrueFalse => TrueFalse(property),
            GridEditor.Choice => Choice(property),
            GridEditor.Color => Color(property),
            GridEditor.Definitions => Definitions(property),
            GridEditor.Handler => HandlerName(property),
            _ => Text(property),
        };
    }

    private void Set(GridProperty property, string value) => Later(() => ValueSet?.Invoke(property.Name, value));

    private TextBox Text(GridProperty property)
    {
        var box = new TextBox { Name = property.Name, Text = property.Written, PlaceholderText = property.Current };
        box.KeyDown += (_, e) =>
        {
            if (e.Key != Key.Enter)
                return;
            e.Handled = true;
            var value = box.Text ?? "";
            if (property.Written is not null || value.Length > 0)
                Set(property, value);
        };
        return box;
    }

    private CheckBox TrueFalse(GridProperty property)
    {
        var box = new CheckBox
        {
            Name = property.Name,
            IsChecked = bool.TryParse(property.Written ?? property.Current, out var on) ? on : null,
        };
        box.Click += (_, _) => Set(property, box.IsChecked == true ? "True" : "False");
        return box;
    }

    private ComboBox Choice(GridProperty property)
    {
        // Flags and other spellings the list doesn't have are kept as an extra entry.
        var written = property.Written;
        var box = new ComboBox
        {
            Name = property.Name,
            ItemsSource = written is null || property.Choices.Contains(written)
                ? property.Choices
                : [.. property.Choices, written],
            SelectedItem = written,
            PlaceholderText = property.Current,
            HorizontalAlignment = HorizontalAlignment.Stretch,
        };
        box.SelectionChanged += (_, _) =>
        {
            if (box.SelectedItem is string value && value != written)
                Set(property, value);
        };
        return box;
    }

    private DockPanel Color(GridProperty property)
    {
        var shown = Avalonia.Media.Color.TryParse(property.Written ?? property.Current, out var color);
        var view = new ColorView { Color = shown ? color : Colors.White };
        var flyout = new Flyout { Content = view };
        var picked = false;
        view.ColorChanged += (_, _) => picked = true;
        flyout.Opened += (_, _) => picked = false;
        // Set once, when the picker closes, rather than for every shade passed over.
        flyout.Closed += (_, _) =>
        {
            if (picked)
                Set(property, view.Color.ToString());
        };

        var swatch = new Button
        {
            Width = 24,
            MinHeight = 24,
            Background = shown ? new SolidColorBrush(color) : Brushes.Transparent,
            BorderBrush = Brushes.Gray,
            BorderThickness = new Thickness(1),
            Flyout = flyout,
        };
        SetDock(swatch, Avalonia.Controls.Dock.Left);
        var text = Text(property);
        text.Margin = new Thickness(4, 0, 0, 0);
        return new DockPanel { Children = { swatch, text } };
    }

    private DockPanel Definitions(GridProperty property)
    {
        var rows = property.Name == "RowDefinitions";
        var each = rows ? "Auto" : "*";
        var parts = property.Written?.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries) ?? [];
        // With none written there is already one, so the first addition writes two.
        string[] longer = parts.Length == 0 ? [each, each] : [.. parts, each];

        var add = new Button { Content = "+", Padding = new Thickness(8, 1) };
        ToolTip.SetTip(add, rows ? "Add row" : "Add column");
        add.Click += (_, _) => Set(property, string.Join(",", longer));
        var remove = new Button { Content = "−", Padding = new Thickness(8, 1), IsEnabled = parts.Length > 0 };
        ToolTip.SetTip(remove, rows ? "Remove last row" : "Remove last column");
        remove.Click += (_, _) =>
        {
            if (parts.Length <= 1)
                Later(() => ValueReset?.Invoke(property.Name));
            else
                Set(property, string.Join(",", parts[..^1]));
        };

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 2, Margin = new Thickness(4, 0, 0, 0), Children = { add, remove } };
        SetDock(buttons, Avalonia.Controls.Dock.Right);
        return new DockPanel { Children = { buttons, Text(property) } };
    }

    private DockPanel HandlerName(GridProperty property)
    {
        var list = new StackPanel();
        var flyout = new Flyout { Content = list };
        foreach (var choice in property.Choices)
        {
            var pick = new Button { Content = choice, HorizontalAlignment = HorizontalAlignment.Stretch, Background = Brushes.Transparent };
            pick.Click += (_, _) =>
            {
                flyout.Hide();
                Set(property, choice);
            };
            list.Children.Add(pick);
        }

        var drop = new Button { Content = "▾", Padding = new Thickness(6, 1), Flyout = flyout, IsEnabled = property.Choices.Count > 0 };
        ToolTip.SetTip(drop, "Use an existing method");
        SetDock(drop, Avalonia.Controls.Dock.Right);
        return new DockPanel { Children = { drop, Text(property) } };
    }

    /// <summary>This method makes the lines for anything the others leave out.</summary>
    /// <returns>The panel.</returns>
    /// <remarks>An event handler is an example.</remarks>
    private StackPanel Others()
    {
        var name = new TextBox { PlaceholderText = "Any other property" };
        var value = new TextBox { PlaceholderText = "Value" };
        var add = new Button { Content = "Add" };
        add.Click += (_, _) =>
        {
            var wanted = name.Text?.Trim() ?? "";
            var text = value.Text ?? "";
            if (wanted.Length > 0 && _properties.All(p => p.Name != wanted || p.Written is null))
                Later(() => ValueSet?.Invoke(wanted, text));
        };
        return new StackPanel { Spacing = 4, Margin = new Thickness(8, 12, 8, 8), Children = { name, value, add } };
    }

    /// <summary>This method runs an action after the control that asked has finished.</summary>
    /// <param name="action">What to do.</param>
    /// <remarks>A change rebuilds the lines, so the control must be let finish first.</remarks>
    private static void Later(Action action) => Dispatcher.UIThread.Post(action);
}
