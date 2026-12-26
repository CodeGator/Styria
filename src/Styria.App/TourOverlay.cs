using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Styria.App;

/// <summary>This class draws the welcome tour over the window.</summary>
/// <remarks>
/// Everything is dimmed except for one part, and a card beside it says what that part is for. A part
/// that is not on screen, such as a closed panel, gets its card in the middle without a highlight.
/// </remarks>
public sealed class TourOverlay : Panel
{
    private const double CardWidth = 340;
    private const double Gap = 12;
    private const double Reach = 5;
    private static readonly IBrush Dim = new SolidColorBrush(Colors.Black, 0.6);

    private readonly Border _card = new() { Width = CardWidth, Padding = new Thickness(16), CornerRadius = new CornerRadius(8), BorderThickness = new Thickness(1) };
    private readonly TextBlock _title = new() { FontSize = 17, FontWeight = FontWeight.SemiBold, TextWrapping = TextWrapping.Wrap };
    private readonly StackPanel _text = new() { Spacing = 8 };
    private readonly TextBlock _count = new() { Opacity = 0.6, VerticalAlignment = VerticalAlignment.Center };
    private readonly Button _back = new() { Content = "Back", Focusable = false };
    private readonly Button _next = new() { Focusable = false, MinWidth = 64 };
    private readonly Button _skip = new() { Content = "Skip tour", Focusable = false, Background = Brushes.Transparent };
    private TourSpot _spot;
    private Rect? _hole;
    private readonly Veil _veil = new() { IsHitTestVisible = false };
    private Rect _cardAt;

    /// <summary>This event is raised when the user asks to go back, go on, or leave.</summary>
    /// <remarks>It is raised by a button or a key.</remarks>
    public event EventHandler<TourMove>? Asked;

    /// <summary>This property finds the control that a spot is.</summary>
    /// <remarks>It gives null if the control is not on screen.</remarks>
    public Func<TourSpot, Control?>? Where { get; set; }

    /// <summary>This property tells whether the highlighted part is on screen.</summary>
    /// <remarks>It is false when the card is in the middle.</remarks>
    public bool IsHighlighting => _hole is not null;

    /// <summary>This constructor creates the overlay, which is hidden until a card is shown.</summary>
    public TourOverlay()
    {
        Background = Brushes.Transparent;
        Focusable = true;
        IsVisible = false;
        _next.Classes.Add("accent");
        _back.Click += (_, _) => Asked?.Invoke(this, TourMove.Back);
        _next.Click += (_, _) => Asked?.Invoke(this, TourMove.Next);
        _skip.Click += (_, _) => Asked?.Invoke(this, TourMove.Finish);

        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _skip, _back, _next } };
        DockPanel.SetDock(buttons, Avalonia.Controls.Dock.Right);
        var footer = new DockPanel { Margin = new Thickness(0, 12, 0, 0), Children = { buttons, _count } };
        _card.Child = new StackPanel { Spacing = 6, Children = { _title, _text, footer } };
        Children.Add(_veil);
        Children.Add(_card);
        LayoutUpdated += (_, _) => Follow();
    }

    /// <summary>This method shows a card, and takes the keyboard.</summary>
    /// <param name="step">The card.</param>
    /// <param name="number">Its place in the tour, from 1.</param>
    /// <param name="count">The number of cards.</param>
    public void Present(TourStep step, int number, int count)
    {
        _spot = step.Spot;
        _title.Text = step.Title;
        _text.Children.Clear();
        foreach (var paragraph in step.Text.Split("\n\n"))
            _text.Children.Add(new TextBlock { Text = paragraph, TextWrapping = TextWrapping.Wrap });
        _count.Text = $"{number} of {count}";
        _back.IsVisible = number > 1;
        _skip.IsVisible = number < count;
        _next.Content = number < count ? "Next" : "Done";
        Paint();
        IsVisible = true;
        _hole = Locate();
        InvalidateMeasure();
        Focus();
    }

    /// <summary>This method hides the overlay.</summary>
    public void Dismiss()
    {
        IsVisible = false;
        _hole = null;
    }

    /// <summary>This method works out where the card goes, given what is highlighted.</summary>
    /// <param name="screen">The whole overlay.</param>
    /// <param name="hole">What is highlighted, or null.</param>
    /// <param name="card">The size of the card.</param>
    /// <returns>The place, and the relative point of the card that is put there.</returns>
    public static (Point At, RelativePoint Pivot) Place(Rect screen, Rect? hole, Size card)
    {
        var middle = (screen.Center, new RelativePoint(0.5, 0.5, RelativeUnit.Relative));
        if (hole is not { } h)
            return middle;
        if (h.Width > screen.Width * 0.6 && h.Height > screen.Height * 0.6)
            return (h.Center, middle.Item2);
        var x = Math.Clamp(h.Center.X, screen.Left + card.Width / 2 + Gap, screen.Right - card.Width / 2 - Gap);
        var y = Math.Clamp(h.Center.Y, screen.Top + card.Height / 2, screen.Bottom - card.Height / 2);
        if (screen.Bottom - h.Bottom >= card.Height + Gap)
            return (new Point(x, h.Bottom + Gap), new RelativePoint(0.5, 0, RelativeUnit.Relative));
        if (h.Top - screen.Top >= card.Height + Gap)
            return (new Point(x, h.Top - Gap), new RelativePoint(0.5, 1, RelativeUnit.Relative));
        if (screen.Right - h.Right >= card.Width + 2 * Gap)
            return (new Point(h.Right + Gap, y), new RelativePoint(0, 0.5, RelativeUnit.Relative));
        if (h.Left - screen.Left >= card.Width + 2 * Gap)
            return (new Point(h.Left - Gap, y), new RelativePoint(1, 0.5, RelativeUnit.Relative));
        // Nothing beside it has room: over it, and it is large.
        return (h.Center, middle.Item2);
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        // Every key is the tour's while it is open: Space would otherwise reach the window behind it.
        e.Handled = true;
        switch (e.Key)
        {
            case Key.Escape:
                Asked?.Invoke(this, TourMove.Finish);
                break;
            case Key.Right or Key.Down or Key.Enter:
                Asked?.Invoke(this, TourMove.Next);
                break;
            case Key.Left or Key.Up when _back.IsVisible:
                Asked?.Invoke(this, TourMove.Back);
                break;
        }
    }

    /// <inheritdoc/>
    protected override Size MeasureOverride(Size availableSize)
    {
        _veil.Measure(availableSize);
        _card.Measure(new Size(CardWidth, availableSize.Height));
        return availableSize;
    }

    /// <inheritdoc/>
    protected override Size ArrangeOverride(Size finalSize)
    {
        _hole = Locate();
        var size = _card.DesiredSize;
        var (at, pivot) = Place(new Rect(finalSize), _hole, size);
        var x = at.X - size.Width * pivot.Point.X;
        var y = at.Y - size.Height * pivot.Point.Y;
        x = Math.Clamp(x, Gap, Math.Max(Gap, finalSize.Width - size.Width - Gap));
        y = Math.Clamp(y, Gap, Math.Max(Gap, finalSize.Height - size.Height - Gap));
        _cardAt = new Rect(new Point(x, y), size);
        _veil.Arrange(new Rect(finalSize));
        _veil.Show(_hole, Accent());
        _card.Arrange(_cardAt);
        return finalSize;
    }

    // The layout may change under a card, as when a panel is dragged away: the highlight follows.
    private void Follow()
    {
        if (!IsVisible)
            return;
        if (Locate() != _hole)
        {
            InvalidateArrange();
        }
    }

    private Rect? Locate()
    {
        if (_spot == TourSpot.None || Where?.Invoke(_spot) is not { IsEffectivelyVisible: true } control
            || control.Bounds.Width <= 0 || control.Bounds.Height <= 0
            || control.TranslatePoint(default, this) is not { } origin)
            return null;
        var rect = new Rect(origin, control.Bounds.Size).Inflate(Reach).Intersect(new Rect(Bounds.Size));
        return rect.Width > 0 && rect.Height > 0 ? rect : null;
    }

    private IBrush Accent() =>
        Application.Current?.TryGetResource("SystemAccentColor", ActualThemeVariant, out var found) == true && found is Color color
            ? new SolidColorBrush(color)
            : Brushes.DodgerBlue;

    // The card wears the theme of the window, which the user may change.
    private void Paint()
    {
        _card.Background = Resource("SystemControlBackgroundAltHighBrush", Brushes.White);
        _card.BorderBrush = Resource("SystemControlForegroundBaseLowBrush", Brushes.Gray);
        var ink = Resource("SystemControlForegroundBaseHighBrush", Brushes.Black);
        _title.Foreground = ink;
        _text.Children.OfType<TextBlock>().ToList().ForEach(t => t.Foreground = ink);
        _count.Foreground = ink;
    }

    private IBrush Resource(string key, IBrush otherwise) =>
        Application.Current?.TryGetResource(key, ActualThemeVariant, out var found) == true && found is IBrush brush ? brush : otherwise;

    /// <summary>This class draws the dimming, with a clear place cut out for what is highlighted.</summary>
    private sealed class Veil : Control
    {
        private Rect? _hole;
        private IBrush _accent = Brushes.DodgerBlue;

        public void Show(Rect? hole, IBrush accent)
        {
            _hole = hole;
            _accent = accent;
            InvalidateVisual();
        }

        public override void Render(DrawingContext context)
        {
            var screen = new Rect(Bounds.Size);
            if (_hole is not { } hole)
            {
                context.DrawRectangle(Dim, null, screen);
                return;
            }

            context.DrawGeometry(Dim, null, new CombinedGeometry(GeometryCombineMode.Exclude,
                new RectangleGeometry(screen), new RectangleGeometry(hole)));
            context.DrawRectangle(null, new Pen(_accent, 2.5), hole, 6, 6);
        }
    }
}
