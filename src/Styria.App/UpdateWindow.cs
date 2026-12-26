using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Styria.Code;

namespace Styria.App;

/// <summary>This class is the window that Help > Check for updates opens.</summary>
/// <remarks>It says whether a newer release is published, and offers its page.</remarks>
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001:Types that own disposable fields should be disposable",
    Justification = "The token source is disposed when the window closes.")]
public sealed class UpdateWindow : Window
{
    private readonly StackPanel _body = new() { Spacing = 8 };
    private readonly Button _again = new() { Content = "Check again", IsEnabled = false };
    private readonly CancellationTokenSource _cancel = new();
    private readonly string _url;

    /// <summary>This property gets the version that is running.</summary>
    public static Version Current => typeof(UpdateWindow).Assembly.GetName().Version!;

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
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8, Children = { _again, close } };
        Content = new StackPanel { Margin = new Thickness(16), Spacing = 12, Children = { _body, buttons } };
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
            _body.Children.Add(new HyperlinkButton
            {
                Content = "Open the download page",
                NavigateUri = new Uri(UpdateCheck.PageOf(release.Version)),
                Padding = default,
            });
        }
        _again.IsEnabled = true;
    }
}
