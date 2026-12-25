using Avalonia.Controls;
using Avalonia.Media;

namespace Notes;

/// <summary>A control of the app's own.</summary>
public class Badge : Border
{
    private readonly TextBlock _text = new() { Foreground = Brushes.White };

    public Badge()
    {
        Background = Brushes.SeaGreen;
        CornerRadius = new(8);
        Padding = new(10, 2);
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Child = _text;
    }

    public string? Label
    {
        get => _text.Text;
        set => _text.Text = value;
    }

    public event EventHandler? Dismissed;

    public void Dismiss() => Dismissed?.Invoke(this, EventArgs.Empty);
}
