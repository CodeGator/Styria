using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Styria.App;

/// <summary>This class is the window that Help > About opens.</summary>
/// <remarks>It shows the program, who made it, its license, and what it is built from.</remarks>
public sealed class AboutWindow : Window
{
    private static readonly IBrush Faint = Brushes.Gray;

    private readonly TabStrip _tabs = new() { HorizontalAlignment = HorizontalAlignment.Center };
    private readonly ContentControl _page = new();

    /// <summary>This constructor creates the window.</summary>
    public AboutWindow()
    {
        Title = "About Styria";
        Icon = AppIcon.Icon;
        Width = 560;
        Height = 540;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        foreach (var name in new[] { "APPLICATION", "CONTRIBUTORS", "LICENSE", "OPEN SOURCE" })
            _tabs.Items.Add(new TabStripItem { Content = name, FontSize = 15 });
        _tabs.SelectionChanged += (_, _) => _page.Content = _tabs.SelectedIndex switch
        {
            1 => Contributors(),
            2 => License(),
            3 => OpenSource(),
            _ => Application(),
        };
        // The first tab is selected as it is added, before anything was listening.
        _page.Content = Application();

        DockPanel.SetDock(_tabs, Avalonia.Controls.Dock.Top);
        _page.Margin = new Thickness(0, 8, 0, 0);
        Content = new DockPanel { Margin = new Thickness(12), Children = { _tabs, _page } };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
    }

    private static TextBlock Words(string text, double size = 14, IBrush? brush = null)
    {
        var block = new TextBlock { Text = text, FontSize = size, TextWrapping = TextWrapping.Wrap };
        if (brush is not null)
            block.Foreground = brush;
        return block;
    }

    /// <summary>This method makes a link to a web page.</summary>
    /// <param name="text">The words to show.</param>
    /// <param name="url">The address the link goes to.</param>
    /// <returns>The control that shows the link.</returns>
    /// <remarks>An address of any other kind is shown as text and cannot be clicked.</remarks>
    private static Control Link(string text, string url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var address) && address.Scheme is "http" or "https"
            ? new HyperlinkButton
            {
                Content = new TextBlock { Text = text, TextTrimming = TextTrimming.CharacterEllipsis },
                NavigateUri = address,
                Padding = default,
            }
            : Words(text);

    private static Control Application()
    {
        using var picture = AssetLoader.Open(new Uri("avares://Styria.App/Assets/codegator.png"));
        var top = new StackPanel
        {
            Spacing = 8,
            Margin = new Thickness(0, 14, 0, 0),
            HorizontalAlignment = HorizontalAlignment.Center,
            Children =
            {
                new Image { Source = new Bitmap(picture), Width = 84, Height = 84 },
                new TextBlock
                {
                    Text = "Styria",
                    FontSize = 40,
                    FontWeight = FontWeight.Bold,
                    Foreground = Brushes.DodgerBlue,
                },
                Words($"Version {typeof(AboutWindow).Assembly.GetName().Version!.ToString(3)}", brush: Faint),
                Words("A visual designer for Avalonia XAML."),
            },
        };
        foreach (var child in top.Children)
            child.HorizontalAlignment = HorizontalAlignment.Center;
        var copyright = Words("\u00A9 2026 by CodeGator.", brush: Faint);
        copyright.HorizontalAlignment = HorizontalAlignment.Center;
        DockPanel.SetDock(copyright, Avalonia.Controls.Dock.Bottom);
        DockPanel.SetDock(top, Avalonia.Controls.Dock.Top);
        return new DockPanel { LastChildFill = false, Children = { copyright, top } };
    }

    private static Control Contributors()
    {
        var list = new StackPanel { Spacing = 6, Margin = new Thickness(4) };
        list.Children.Add(Words("Thank you to everyone who has helped to make Styria. Point at a name to see what they did."));
        foreach (var (heading, people) in About.Credits(About.Built("CONTRIBUTORS.md") ?? ""))
        {
            var title = Words(heading.ToUpperInvariant() + (heading == "People" ? $"  ({people.Count})" : ""));
            title.FontWeight = FontWeight.Bold;
            title.Margin = new Thickness(0, 10, 0, 0);
            list.Children.Add(title);
            var names = new WrapPanel { ItemSpacing = 7, LineSpacing = 6 };
            foreach (var person in people)
            {
                var name = (person.HandleUrl ?? person.Url) is { } url ? Link(person.Shown, url) : Words(person.Shown, 15);
                ToolTip.SetTip(name, person.About);
                var item = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 7, Children = { name } };
                // A name and the dot after it stay together, so no line starts with a dot.
                if (person != people[^1])
                    item.Children.Add(Words("\u00B7", 15, Faint));
                names.Children.Add(item);
            }

            list.Children.Add(names);
        }

        return new ScrollViewer { Content = list };
    }

    private static Control License() => new ScrollViewer
    {
        Content = new SelectableTextBlock
        {
            Text = About.Built("LICENSE") ?? "No license has been chosen for Styria yet.",
            FontSize = 12.5,
            TextWrapping = TextWrapping.Wrap,
            Margin = new Thickness(8),
        },
    };

    private static Control OpenSource()
    {
        var all = About.Components();
        var find = new TextBox { PlaceholderText = "Find a component" };
        var list = new ListBox { Width = 200, FontSize = 12.5 };
        var shown = new ContentControl { Margin = new Thickness(10, 0, 0, 0) };
        list.SelectionChanged += (_, _) => shown.Content =
            (list.SelectedItem as ListBoxItem)?.Tag is Component chosen ? Details(chosen) : null;

        void Filter()
        {
            var wanted = find.Text?.Trim() ?? "";
            var items = all.Where(c => c.Name.Contains(wanted, StringComparison.OrdinalIgnoreCase)
                    || c.License.Contains(wanted, StringComparison.OrdinalIgnoreCase))
                .Select(c =>
                {
                    var item = new ListBoxItem
                    {
                        Content = new TextBlock { Text = c.Name, TextTrimming = TextTrimming.CharacterEllipsis },
                        Tag = c,
                    };
                    ToolTip.SetTip(item, $"{c.Name} {c.Version}".Trim());
                    return item;
                })
                .ToList();
            list.ItemsSource = items;
            list.SelectedItem = items.FirstOrDefault();
        }

        find.TextChanged += (_, _) => Filter();
        Filter();

        var intro = Words("Styria is built using these components:", 12, Faint);
        DockPanel.SetDock(intro, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(find, Avalonia.Controls.Dock.Top);
        DockPanel.SetDock(list, Avalonia.Controls.Dock.Left);
        find.Margin = new Thickness(0, 4, 0, 8);
        return new DockPanel { Children = { intro, find, list, shown } };
    }

    private static Control Details(Component component)
    {
        var head = new StackPanel { Spacing = 4 };
        head.Children.Add(Words($"{component.Name}  {component.Version}".Trim(), 18));
        if (component.Link.Length > 0)
            head.Children.Add(Link(component.Link, component.Link));
        if (component.Description.Length > 0)
        {
            var description = Words(component.Description, 13);
            description.MaxLines = 4;
            description.TextTrimming = TextTrimming.CharacterEllipsis;
            head.Children.Add(description);
        }

        head.Children.Add(Words($"License: {(component.License.Length > 0 ? component.License : "see below")}", 13, Faint));
        DockPanel.SetDock(head, Avalonia.Controls.Dock.Top);
        return new DockPanel
        {
            Children =
            {
                head,
                new ScrollViewer
                {
                    Margin = new Thickness(0, 8, 0, 0),
                    Content = new SelectableTextBlock
                    {
                        Text = component.Text,
                        FontSize = 12,
                        TextWrapping = TextWrapping.Wrap,
                    },
                },
            },
        };
    }
}
