using Avalonia;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml.Styling;
using Avalonia.Threading;
using Avalonia.Themes.Fluent;
using Styria.Code;

namespace Styria.App;

/// <summary>This class is the application that shows the designer.</summary>
public sealed class DesignerApp : Application
{
    /// <summary>This method loads the application's styles.</summary>
    public override void Initialize()
    {
        Styles.Add(new FluentTheme());
        Styles.Add(new Dock.Avalonia.Themes.Fluent.DockFluentTheme());
        Styles.Add(new StyleInclude(new Uri("avares://Styria.App/"))
        {
            Source = new Uri("avares://Avalonia.Controls.ColorPicker/Themes/Fluent/Fluent.xaml"),
        });
        Styles.Add(new StyleInclude(new Uri("avares://Styria.App/"))
        {
            Source = new Uri("avares://AvaloniaEdit/Themes/Fluent/AvaloniaEdit.xaml"),
        });
    }

    /// <summary>This method shows the main window once the framework is ready.</summary>
    public override void OnFrameworkInitializationCompleted()
    {
        Preferences.Apply(Preferences.Default.Theme);
        // Left to take its course afterwards; this only has it written down.
        Dispatcher.UIThread.UnhandledException += (_, e) => CrashLog.Write(e.Exception, "Unhandled exception on the window's thread");
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var layout = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Styria", "layout.json");
            // Someone who had a layout kept before there was a tour has found their way around,
            // unless they have since asked for it.
            if (File.Exists(layout) && !Preferences.Default.TourRecorded)
                Preferences.Default.TourSeen = true;
            // Started again by the helper that installed an update: the report says how it went, and which form was open.
            UpdateReport? report = null;
            var path = desktop.Args?.FirstOrDefault();
            if (desktop.Args is [UpdateInstall.AfterUpdate, var reportFile, ..])
            {
                report = UpdateInstall.ReadReport(reportFile);
                path = report?.Session is { } open && File.Exists(open) ? open : null;
                UpdateInstall.Tidy(Path.GetDirectoryName(Path.GetFullPath(reportFile)));
            }
            else
            {
                UpdateInstall.Tidy();
            }

            // A picture of the window for the documents: Styria --screenshot <png> <view> <file> [element].
            if (desktop.Args is ["--screenshot", var picture, var view, var form, ..] shot)
            {
                Preferences.Apply(AppTheme.Light);
                var window = new MainWindow(form, Path.Combine(Path.GetTempPath(), "styria-screenshot", "layout.json")) { Width = 1200, Height = 760 };
                window.Opened += async (_, _) =>
                {
                    await window.SaveScreenshot(picture, view, shot.Length > 4 ? shot[4] : null);
                    desktop.Shutdown();
                };
                desktop.MainWindow = window;
                base.OnFrameworkInitializationCompleted();
                return;
            }

            MainWindow Designer() => new(path, layout)
            {
                TourAtStart = desktop.Args is not { Length: > 0 },
                Updated = report,
            };

            // The splash screen is for a plain start: someone opening a file is waiting for it,
            // and so is someone whose update has just been installed.
            if (desktop.Args is { Length: > 0 })
                desktop.MainWindow = Designer();
            else
                SplashWindow.ShowBefore(desktop, Designer);
        }
        base.OnFrameworkInitializationCompleted();
    }
}

internal static class Program
{
    [STAThread]
    public static int Main(string[] args)
    {
        CrashLog.Watch();
        return AppBuilder.Configure<DesignerApp>().UsePlatformDetect().StartWithClassicDesktopLifetime(args);
    }
}
