using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Notes;

/// <summary>The sample application.</summary>
public class App : Application
{
    /// <summary>Loads the application's XAML.</summary>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>Shows the main window once the framework is ready.</summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow { DataContext = new NoteViewModel() };
        base.OnFrameworkInitializationCompleted();
    }
}
