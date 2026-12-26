using Avalonia.Controls;
using Avalonia.Media;

namespace Notes;

/// <summary>This class is a small green label with rounded corners, such as "3 new".</summary>
/// <remarks>It is a custom control of this sample, so Styria has one of the project's own to draw.</remarks>
public class Badge : Border
{
    private readonly TextBlock _text = new() { Foreground = Brushes.White };

    /// <summary>This property is the text shown on the badge.</summary>
    public string? Label
    {
        get => _text.Text;
        set => _text.Text = value;
    }

    /// <summary>This event is raised when the badge asks to be dismissed.</summary>
    public event EventHandler? Dismissed;

    /// <summary>This constructor creates a badge.</summary>
    public Badge()
    {
        Background = Brushes.SeaGreen;
        CornerRadius = new(8);
        Padding = new(10, 2);
        HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        Child = _text;
    }

    /// <summary>This method asks for the badge to be dismissed.</summary>
    /// <remarks>It only raises the Dismissed event. What happens next is up to the handler.</remarks>
    public void Dismiss() => Dismissed?.Invoke(this, EventArgs.Empty);
}
