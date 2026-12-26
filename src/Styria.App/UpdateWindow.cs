using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Styria.Code;

namespace Styria.App;

/// <summary>This class is the window that Help > Check for updates opens.</summary>
/// <remarks>
/// It says whether a newer release is published, and offers its page. A copy that the installer put there
/// can also download the release's installer, which the window gives to its caller to run.
/// </remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "The token source is disposed when the window closes.")]
public sealed class UpdateWindow : Window
{
    private readonly StackPanel _body = new() { Spacing = 8 };
    private readonly Button _again = new() { Content = "Check again", IsEnabled = false };
    private readonly CancellationTokenSource _cancel = new();
    private readonly string _url;
    private readonly Button _install = new() { Content = "Download and install", IsVisible = false };
    private readonly ProgressBar _progress = new() { IsVisible = false, Minimum = 0, Maximum = 1 };
    private Release? _newer;

    /// <summary>This property gets the version that is running.</summary>
    public static Version Current => typeof(UpdateWindow).Assembly.GetName().Version!;

    /// <summary>This property tells whether this copy can replace itself with a newer one.</summary>
    /// <remarks>Only the copy the installer put there can; a portable or development copy can't.</remarks>
    public bool CanInstall { get; set; } = UpdateInstall.InstalledHere();

    /// <summary>This constructor creates the window.</summary>
    /// <param name="url">The address to ask for the latest release.</param>
    public UpdateWindow(string url = UpdateCheck.Latest)
    {
        _url = url;
        Title = "Check for updates";
        Icon = AppIcon.Icon;
        Width = 440;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var close = new Button { Content = "Close" };
        close.Click += (_, _) => Close();
        _again.Click += (_, _) => Ask();
        _install.Classes.Add("accent");
        _install.Click += (_, _) => Install();
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _install, _again, close } };
        Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { _body, _progress, buttons } };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
        Opened += (_, _) => Ask();
        Closed += (_, _) =>
        {
            _cancel.Cancel();
            _cancel.Dispose();
        };
    }

    private static TextBlock Words(string text, IBrush? brush = null) =>
        new() { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = brush };

    // An event handler can't be awaited, so nothing may escape from it: that would end the program.
    private async void Ask()
    {
        try
        {
            await AskCore();
        }
        catch (OperationCanceledException)
        {
            // The window was closed.
        }
        catch (Exception e)
        {
            CrashLog.Write(e, "The check for updates failed");
            _body.Children.Clear();
            _body.Children.Add(Words($"The check failed: {e.Message}", Brushes.IndianRed));
            _again.IsEnabled = true;
        }
    }

    private async Task AskCore()
    {
        _again.IsEnabled = false;
        _install.IsVisible = false;
        _body.Children.Clear();
        _body.Children.Add(Words($"You have Styria {Current.ToString(3)}."));
        _body.Children.Add(Words("Looking for a newer version…", Brushes.Gray));
        var answer = await UpdateCheck.AskAsync(_url, cancel: _cancel.Token);
        _body.Children.RemoveAt(1);
        if (answer.Release is not { } release)
            _body.Children.Add(Words(answer.Problem ?? "The check failed.", Brushes.IndianRed));
        else if (!UpdateCheck.IsNewer(release.Version, Current))
            _body.Children.Add(Words($"Styria is up to date (the newest version is {release.Version.ToString(3)}).", Brushes.SeaGreen));
        else
        {
            _body.Children.Add(Words($"A new version is available: Styria {release.Version.ToString(3)}.", Brushes.DarkOrange));
            if (release.Notes.Length > 0)
                _body.Children.Add(new ScrollViewer { MaxHeight = 160, Content = Words(release.Notes, Brushes.Gray) });
            _newer = release;
            if (CanInstall)
                _install.IsVisible = true;
            else
                _body.Children.Add(Words("This copy was not put here by the installer, so it can't replace itself. "
                    + "Download the new version from its page.", Brushes.Gray));
            _body.Children.Add(new HyperlinkButton
            {
                Content = "Open the download page",
                NavigateUri = new Uri(UpdateCheck.PageOf(release.Version)),
                Padding = default,
            });
        }
        _again.IsEnabled = true;
    }

    // An event handler can't be awaited, so nothing may escape from it: that would end the program.
    private async void Install()
    {
        if (_newer is not { } release)
            return;
        _install.IsEnabled = _again.IsEnabled = false;
        _progress.IsVisible = true;
        _progress.Value = 0;
        var note = Words("Downloading the installer…", Brushes.Gray);
        _body.Children.Add(note);
        try
        {
            var progress = new Progress<(long Done, long Total)>(p =>
            {
                _progress.IsIndeterminate = p.Total == 0;
                _progress.Value = p.Total == 0 ? 0 : (double)p.Done / p.Total;
            });
            var answer = await UpdateDownload.FetchAsync(release.Version, progress, _cancel.Token);
            if (answer.Ready is { } ready)
            {
                Close(ready);
                return;
            }

            _body.Children.Remove(note);
            _body.Children.Add(Words(answer.Problem ?? "The download failed.", Brushes.IndianRed));
        }
        catch (OperationCanceledException)
        {
            // The window was closed.
            return;
        }
        catch (Exception e)
        {
            CrashLog.Write(e, "The download of an update failed");
            _body.Children.Remove(note);
            _body.Children.Add(Words($"The download failed: {e.Message}", Brushes.IndianRed));
        }

        _progress.IsVisible = false;
        _install.IsEnabled = _again.IsEnabled = true;
    }
}
