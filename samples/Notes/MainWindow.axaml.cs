using Avalonia.Controls;

namespace Notes;

/// <summary>The sample's main window.</summary>
public partial class MainWindow : Window
{
    /// <summary>Makes the window and loads its XAML.</summary>
    public MainWindow() => InitializeComponent();

    private void OnDismissed(object? sender, EventArgs e)
    {
    }
}
