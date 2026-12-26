using Avalonia.Controls;

namespace Notes;

/// <summary>This class is the sample's main window.</summary>
public partial class MainWindow : Window
{
    /// <summary>This constructor creates the window and loads its XAML.</summary>
    public MainWindow() => InitializeComponent();

    private void OnDismissed(object? sender, EventArgs e)
    {
    }
}
