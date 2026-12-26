using Avalonia.Controls;
using Avalonia.Media;

namespace Notes;

/// <summary>A control of the app's own.</summary>
public class Badge : Border
{
    private readonly TextBlock _text = new() { Foreground = Brushes.White };

    /// <summary>The words on the badge.</summary>
    public string? Label
    {
        get => _text.Text;
        set => _text.Text = value;
    }

    /// <summary>Raised when the badge is dismissed.</summary>
    public event EventHandler? Dismissed;

    /// <summary>Makes a badge.</summary>
    public Badge()
    {
        Background = Brushes.SeaGreen;
        CornerRadius = new(8);
        Padding = new(10, 2);
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Child = _text;
    }

    /// <summary>Dismisses the badge.</summary>
    public void Dismiss() => Dismissed?.Invoke(this, EventArgs.Empty);
}
