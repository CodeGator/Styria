using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;

namespace Notes;

/// <summary>This class is the sample application.</summary>
public class App : Application
{
    /// <summary>This method loads the application's XAML.</summary>
    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    /// <summary>This method shows the main window once the framework is ready.</summary>
    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
            desktop.MainWindow = new MainWindow { DataContext = new NoteViewModel() };
        base.OnFrameworkInitializationCompleted();
    }
}
