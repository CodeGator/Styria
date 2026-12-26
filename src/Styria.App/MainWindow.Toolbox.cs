using System.Text.Json;
using Styria.Preview;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;

namespace Styria.App;

/// <summary>This class shows the controls that can be added, each as a picture.</summary>
/// <remarks>Its name is in its tip.</remarks>
public sealed partial class MainWindow
{
    private static readonly FontFamily Icons = new("avares://Styria.App/Assets/Phosphor.ttf#Phosphor");

    // Codes in the icon font. A control without one of these shows the start of its name.
    private static readonly Dictionary<string, string> IconOf = new()
    {
        ["TextBlock"] = "\uE6EE",
        ["Button"] = "\uE7C8",
        ["TextBox"] = "\uEB0A",
        ["CheckBox"] = "\uE186",
        ["RadioButton"] = "\uEB08",
        ["ComboBox"] = "\uE140",
        ["Slider"] = "\uE434",
        ["ProgressBar"] = "\uE0C6",
        ["Separator"] = "\uE32A",
        ["StackPanel"] = "\uE5A2",
        ["Grid"] = "\uE464",
        ["Border"] = "\uE69A",
    };

    private static readonly string[] Layouts = ["StackPanel", "Grid", "Border"];

    private readonly Dictionary<string, Button> _toolButtons = [];
    private readonly StackPanel _projectTools = new() { Spacing = 2 };

    private HashSet<string>? _hiddenTools;

    private string? ToolboxFile =>
        _layoutFile is null ? null : Path.Combine(Path.GetDirectoryName(_layoutFile)!, "toolbox.json");

    /// <summary>This property lists the toolbox entries the user has put away.</summary>
    /// <remarks>They are kept by namespace and name.</remarks>
    private HashSet<string> HiddenTools
    {
        get
        {
            if (_hiddenTools is not null)
                return _hiddenTools;
            _hiddenTools = [];
            try
            {
                if (ToolboxFile is { } file && File.Exists(file) && new FileInfo(file).Length < 64 * 1024)
                    _hiddenTools.UnionWith(JsonSerializer.Deserialize<string[]>(File.ReadAllText(file)) ?? []);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
            {
            }

            return _hiddenTools;
        }
    }

    /// <summary>This property gets the control whose button is lit, if any.</summary>
    public string? LitTool => _toolButtons.FirstOrDefault(b => Equals(b.Value.BorderBrush, Brushes.DodgerBlue)).Key;

    /// <summary>This method takes a control's button off the toolbox.</summary>
    /// <param name="key">The control's key among the buttons.</param>
    public void HideTool(string key)
    {
        HiddenTools.Add(key);
        KeepHiddenTools();
    }

    /// <summary>This method puts back every button taken off the toolbox.</summary>
    public void ShowHiddenTools()
    {
        HiddenTools.Clear();
        KeepHiddenTools();
    }

    /// <summary>This method makes a control's key among the buttons.</summary>
    /// <param name="item">The control.</param>
    /// <returns>The key.</returns>
    /// <remarks>
    /// A project's own control may share a name with another, so the key can't be the name alone.
    /// </remarks>
    private static string ToolKey(PaletteItem item) => item.Space is null ? item.Name : $"{item.Space}.{item.Name}";

    private void KeepHiddenTools()
    {
        ShowProjectTools();
        LightTool();
        if (ToolboxFile is not { } file)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            SafeFile.Write(file, JsonSerializer.SerializeToUtf8Bytes(HiddenTools.ToArray()));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            _status.Text = $"Could not remember that: {e.Message}";
        }
    }

    /// <summary>This method lists the controls of the project and the libraries it uses.</summary>
    private void ShowProjectTools()
    {
        foreach (var key in _toolButtons.Keys.Where(k => k.Contains('.')).ToList())
            _toolButtons.Remove(key);
        _projectTools.Children.Clear();
        var found = _project is null ? [] : XamlPreview.ProjectPalette(_project, ClassName);
        foreach (var group in found.Where(i => !HiddenTools.Contains(ToolKey(i))).GroupBy(i => i.Library))
        {
            var row = new WrapPanel();
            foreach (var item in group)
            {
                var button = ToolButton(item);
                var hide = new MenuItem { Header = $"Hide {item.Name}" };
                hide.Click += (_, _) => HideTool(ToolKey(item));
                button.ContextMenu = new ContextMenu { ItemsSource = new[] { hide } };
                row.Children.Add(button);
            }

            _projectTools.Children.Add(Heading(group.Key ?? "Project"));
            _projectTools.Children.Add(row);
        }
    }

    private static TextBlock Heading(string title) => new() { Text = title, FontSize = 11, Opacity = 0.6 };

    private Control BuildToolbox()
    {
        var groups = new StackPanel { Spacing = 2, Margin = new Thickness(6) };
        foreach (var (title, layouts) in new[] { ("Layouts", true), ("Controls", false) })
        {
            var row = new WrapPanel();
            foreach (var item in XamlPreview.Palette.Where(i => Layouts.Contains(i.Name) == layouts))
                row.Children.Add(ToolButton(item));
            groups.Children.Add(Heading(title));
            groups.Children.Add(row);
        }

        groups.Children.Add(_projectTools);
        return new ScrollViewer { Content = groups };
    }

    private Button ToolButton(PaletteItem item)
    {
        var mine = item.Space is not null;
        var icon = new TextBlock
        {
            // A project's own are told apart by name, beside a sign for what kind they are.
            Text = mine ? item.IsForm ? "\uE1DA" : "\uE596"
                : IconOf.TryGetValue(item.Name, out var sign) ? sign : item.Name[..2],
            FontFamily = Icons,
            FontSize = 20,
            VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center,
            TextAlignment = TextAlignment.Center,
        };
        var button = new Button
        {
            Content = mine
                ? new StackPanel
                {
                    Orientation = Avalonia.Layout.Orientation.Horizontal,
                    Spacing = 4,
                    Children =
                    {
                        icon,
                        new TextBlock { Text = item.Name, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center },
                    },
                }
                : icon,
            Width = mine ? double.NaN : 34,
            Height = 34,
            Padding = mine ? new Thickness(6, 0) : default,
            Margin = new Thickness(1),
            Background = Brushes.Transparent,
            BorderThickness = new Thickness(1),
            BorderBrush = Brushes.Transparent,
            HorizontalContentAlignment = Avalonia.Layout.HorizontalAlignment.Center,
            VerticalContentAlignment = Avalonia.Layout.VerticalAlignment.Center,
        };
        AutomationProperties.SetName(button, item.Name);
        var kind = mine ? $"{ToolKey(item)}{(item.IsForm ? ", a user control" : "")}" : item.Name;
        if (item.Library is not null)
            kind += $", from {item.Library}";
        ToolTip.SetTip(button, $"{kind}\nClick to add, or drag onto the design or the tree");
        button.Click += (_, _) =>
        {
            // A drag that ends back on the button is not also a click.
            if (!_dragging)
                Add(item);
        };
        button.AddHandler(PointerPressedEvent, (_, e) =>
        {
            _dragging = false;
            if (e.GetCurrentPoint(button).Properties.IsLeftButtonPressed)
                _press = (item, null, At(e, this));
        }, handledEventsToo: true);
        button.AddHandler(PointerMovedEvent, (_, e) => Drag(e), handledEventsToo: true);
        button.AddHandler(PointerReleasedEvent, (_, e) => Drop(), RoutingStrategies.Tunnel);
        button.PointerCaptureLost += (_, _) => Dispatcher.UIThread.Post(CancelDrag);
        _toolButtons[ToolKey(item)] = button;
        return button;
    }

    /// <summary>This method lights up the kind of the selected element and brings it into view.</summary>
    private void LightTool()
    {
        string? kind = null;
        if (_selected is { } id && _document?.Elements[id] is { } element)
        {
            // A library's and the project's own are known by their full names.
            kind = XamlPreview.TypeName(element.NamespaceUri, element.LocalName) is { } full
                && _toolButtons.ContainsKey(full) ? full : element.LocalName;
        }
        foreach (var (name, button) in _toolButtons)
        {
            if (name == kind)
            {
                button.BorderBrush = Brushes.DodgerBlue;
                button.Background = new SolidColorBrush(Colors.DodgerBlue, 0.25);
                button.BringIntoView();
            }
            else
            {
                button.BorderBrush = Brushes.Transparent;
                button.Background = Brushes.Transparent;
            }
        }
    }
}
