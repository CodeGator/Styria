using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;

namespace Styria.App;

/// <summary>This class is the window that Help > User guide opens.</summary>
/// <remarks>It has the contents at the left and the guide beside them.</remarks>
public sealed class GuideWindow : Window
{
    private const double TextSize = 14.5;

    private readonly ListBox _contents = new() { Width = 220 };
    private readonly StackPanel _pages = new() { Spacing = 8, Margin = new Thickness(20, 8, 24, 8) };
    private readonly ScrollViewer _scroller;
    private readonly List<Control> _headings = [];
    private bool _following;

    /// <summary>This property gets the section being shown, counting from zero.</summary>
    public int Section => _contents.SelectedIndex;

    /// <summary>This constructor creates the window.</summary>
    public GuideWindow()
    {
        Title = "Styria user guide";
        Icon = AppIcon.Icon;
        Width = 920;
        Height = 680;
        MinWidth = 480;
        MinHeight = 300;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        foreach (var section in UserGuide.Sections)
        {
            Head(section.Title);
            foreach (var text in section.Text)
                _pages.Children.Add(Paragraph(text));
            if (section.Picture is { } name)
                _pages.Children.Add(Picture(name));
        }

        Head(UserGuide.KeysTitle);
        _pages.Children.Add(Keys());
        // So that the last sections can be brought to the top too.
        _pages.Children.Add(new Border { Height = 500 });

        _contents.ItemsSource = _headings.Select(h => (string)h.Tag!).ToArray();
        _contents.SelectedIndex = 0;
        _contents.SelectionChanged += (_, _) =>
        {
            if (!_following)
                GoTo(_contents.SelectedIndex);
        };
        _scroller = new ScrollViewer { Content = _pages };
        _scroller.ScrollChanged += (_, _) => Follow();

        DockPanel.SetDock(_contents, Avalonia.Controls.Dock.Left);
        Content = new DockPanel { Children = { _contents, _scroller } };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
    }

    /// <summary>This method scrolls to a section, as a click in the contents does.</summary>
    /// <param name="section">The section to show, from zero.</param>
    public void GoTo(int section)
    {
        if (section < 0 || section >= _headings.Count)
            return;
        _following = true;
        _contents.SelectedIndex = section;
        _scroller.Offset = new Vector(0, _headings[section].Bounds.Top + _pages.Margin.Top);
        _following = false;
    }

    // The section being read is the last whose heading has reached the top.
    private void Follow()
    {
        if (_following)
            return;
        var top = _scroller.Offset.Y + 60;
        _following = true;
        _contents.SelectedIndex = Math.Max(0, _headings.FindLastIndex(h => h.Bounds.Top <= top));
        _following = false;
    }

    private void Head(string title)
    {
        var heading = new TextBlock
        {
            Text = title,
            Tag = title,
            FontSize = 20,
            FontWeight = FontWeight.Bold,
            Margin = new Thickness(0, _headings.Count == 0 ? 0 : 18, 0, 0),
        };
        _headings.Add(heading);
        _pages.Children.Add(heading);
    }

    private static Control Paragraph(string text)
    {
        if (text.StartsWith("## ", StringComparison.Ordinal))
        {
            return new TextBlock
            {
                Text = text[3..],
                FontSize = 16,
                FontWeight = FontWeight.Bold,
                Margin = new Thickness(0, 8, 0, 0),
            };
        }

        if (!text.StartsWith("• ", StringComparison.Ordinal))
            return new SelectableTextBlock { Text = text, FontSize = TextSize, TextWrapping = TextWrapping.Wrap };

        // What comes before an item's first ": " stands out.
        var item = text[2..];
        var end = item.IndexOf(": ", StringComparison.Ordinal) + 1;
        var words = new SelectableTextBlock { FontSize = TextSize, TextWrapping = TextWrapping.Wrap };
        words.Inlines =
        [
            new Run(item[..end]) { FontWeight = FontWeight.SemiBold },
            new Run(item[end..]),
        ];
        // Beside its bullet, so that further lines are indented too.
        var bullet = new TextBlock { Text = "•", FontSize = TextSize, Margin = new Thickness(6, 0, 8, 0) };
        DockPanel.SetDock(bullet, Avalonia.Controls.Dock.Left);
        return new DockPanel { Children = { bullet, words } };
    }

    private static Control Picture(string name)
    {
        using var stream = AssetLoader.Open(new Uri($"avares://Styria.App/Guide/{name}.png"));
        return new Image
        {
            Source = new Bitmap(stream),
            Stretch = Stretch.Uniform,
            StretchDirection = StretchDirection.DownOnly,
            Margin = new Thickness(0, 8, 0, 0),
        };
    }

    private static Control Keys()
    {
        var table = new Grid { ColumnDefinitions = new ColumnDefinitions("Auto,*") };
        foreach (var (key, does) in UserGuide.Shortcuts)
        {
            var row = table.RowDefinitions.Count;
            table.RowDefinitions.Add(new RowDefinition(GridLength.Auto));
            var name = new TextBlock { Text = key, FontWeight = FontWeight.SemiBold, Margin = new Thickness(0, 3, 24, 3) };
            var what = new TextBlock { Text = does, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 3) };
            Grid.SetRow(name, row);
            Grid.SetRow(what, row);
            Grid.SetColumn(what, 1);
            table.Children.AddRange([name, what]);
        }

        return table;
    }
}
