using System.Diagnostics;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Media;
using Avalonia.Threading;

namespace Styria.App;

/// <summary>This class is the small window that plays the splash screen before the designer opens.</summary>
/// <remarks>It ends by itself, or on a click or key press.</remarks>
internal sealed class SplashWindow : Window
{
    private const double Fade = 0.45;

    private readonly SplashView _view = new() { ClipToBounds = true };
    private readonly Stopwatch _clock = new();
    private readonly Action<SplashWindow> _finished;
    private bool _over;

    private SplashWindow(Action<SplashWindow> finished)
    {
        _finished = finished;
        Title = "Styria";
        Width = 640;
        Height = 380;
        CanResize = false;
        ShowInTaskbar = false;
        Topmost = true;
        WindowDecorations = WindowDecorations.None;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Background = new SolidColorBrush(Color.FromRgb(0x2A, 0x16, 0x30));
        Content = _view;

        PointerPressed += (_, _) => Finish();
        KeyDown += (_, _) => Finish();
        Opened += (_, _) =>
        {
            _clock.Start();
            RequestAnimationFrame(Frame);
            // Should no frames be drawn (a locked screen, say), the designer still opens.
            DispatcherTimer.RunOnce(Finish, TimeSpan.FromSeconds(SplashView.Length + 1));
        };
    }

    /// <summary>This method plays the splash screen, and opens the main window once it has gone.</summary>
    /// <param name="desktop">The application's lifetime.</param>
    /// <param name="create">Makes the main window.</param>
    public static void ShowBefore(IClassicDesktopStyleApplicationLifetime desktop, Func<Window> create) =>
        desktop.MainWindow = new SplashWindow(splash =>
        {
            splash.Hide();
            var main = create();
            desktop.MainWindow = main;
            main.Show();
            main.Activate();
            // Closed last: closing the only window would end the program.
            splash.Close();
        });

    /// <inheritdoc/>
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        // Closing the splash (Alt+F4) skips it; a shutdown is left to happen.
        if (!_over && e.CloseReason is not (WindowCloseReason.OSShutdown or WindowCloseReason.ApplicationShutdown))
        {
            e.Cancel = true;
            Finish();
        }

        base.OnClosing(e);
    }

    private void Frame(TimeSpan now)
    {
        if (_over) return;
        var time = _clock.Elapsed.TotalSeconds;
        if (time >= SplashView.Length)
        {
            Finish();
            return;
        }

        _view.Time = time;
        _view.Opacity = Math.Clamp((SplashView.Length - time) / Fade, 0, 1);
        _view.InvalidateVisual();
        RequestAnimationFrame(Frame);
    }

    private void Finish()
    {
        if (_over) return;
        _over = true;
        // Posted, so that no window is made or closed from inside a frame or an input event.
        Dispatcher.UIThread.Post(() => _finished(this));
    }
}
