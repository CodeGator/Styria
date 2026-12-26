using System.Runtime.CompilerServices;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Styria.App;

namespace Styria.Tests;

public class TourTests
{
    /// <summary>No test reads or writes the user's own preferences.</summary>
    [ModuleInitializer]
    internal static void Start() => Preferences.Default = new Preferences(null);

    private static string[] Examples() =>
        Directory.GetDirectories(Path.GetTempPath(), $"styria-tour-{Environment.ProcessId}-*");

    [Fact]
    public void Every_card_says_something_and_the_cards_without_the_example_come_first()
    {
        Assert.All(Tour.Steps, s => Assert.False(string.IsNullOrWhiteSpace(s.Title + s.Text)));
        Assert.False(Tour.Steps[0].InForm);
        Assert.Equal(TourSpot.None, Tour.Steps[0].Spot);
        var first = Tour.Steps.ToList().FindIndex(s => s.InForm);
        Assert.All(Tour.Steps.Take(first), s => Assert.False(s.InForm));
        Assert.All(Tour.Steps.Skip(first), s => Assert.True(s.InForm));
        // The example has the button the tour selects.
        var document = Styria.Model.XamlDocument.FromBytes(System.Text.Encoding.UTF8.GetBytes(Tour.Example));
        Assert.Equal("Button", document.Elements[Tour.ExampleButton].LocalName);
    }

    [Fact]
    public void The_card_goes_where_there_is_room()
    {
        var screen = new Rect(0, 0, 1200, 800);
        var card = new Size(340, 250);
        var (at, pivot) = TourOverlay.Place(screen, new Rect(0, 30, 1200, 40), card);
        Assert.Equal(0, pivot.Point.Y);
        Assert.True(at.Y > 70);
        Assert.Equal(1, TourOverlay.Place(screen, new Rect(0, 700, 1200, 40), card).Pivot.Point.Y);
        (at, pivot) = TourOverlay.Place(screen, new Rect(0, 100, 150, 600), card);
        Assert.Equal((162d, 0d), (at.X, pivot.Point.X));
        (at, pivot) = TourOverlay.Place(screen, new Rect(1050, 100, 150, 600), card);
        Assert.Equal((1038d, 1d), (at.X, pivot.Point.X));
        Assert.Equal(screen.Center, TourOverlay.Place(screen, null, card).At);
        var big = new Rect(150, 60, 900, 700);
        Assert.Equal(big.Center, TourOverlay.Place(screen, big, card).At);
    }

    [Fact]
    public Task Keys_go_through_the_tour_and_none_reach_the_window_behind() => PreviewTests.Session.Dispatch(async () =>
    {
        var window = new MainWindow(null) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await window.StartTour();
        Dispatcher.UIThread.RunJobs();
        var overlay = window.GetVisualDescendants().OfType<TourOverlay>().Single();
        Assert.True(overlay.IsVisible);
        Assert.Equal(0, window.TourCard);

        window.KeyPress(Key.Right, RawInputModifiers.None, PhysicalKey.ArrowRight, null);
        Assert.Equal(1, window.TourCard);
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        window.KeyPress(Key.Left, RawInputModifiers.None, PhysicalKey.ArrowLeft, null);
        Assert.Equal(0, window.TourCard);
        // A key that is nobody's here, and one that would be the window's, change nothing.
        window.KeyPress(Key.F1, RawInputModifiers.None, PhysicalKey.F1, null);
        Assert.Equal(0, window.TourCard);
        Assert.Empty(window.OwnedWindows);

        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, null);
        Assert.Null(window.TourCard);
        Assert.False(overlay.IsVisible);
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task The_tour_opens_an_example_shows_every_card_and_puts_everything_back() => PreviewTests.Session.Dispatch(async () =>
    {
        var window = new MainWindow(null) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var overlay = window.GetVisualDescendants().OfType<TourOverlay>().Single();
        await window.StartTour();
        Assert.True(Preferences.Default.TourSeen);
        Assert.Empty(Examples());

        var highlighted = new List<TourSpot>();
        for (var k = 0; k < Tour.Steps.Count; k++)
        {
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(k, window.TourCard);
            Assert.Equal(Tour.Steps[k].InForm, window.Title!.Contains("Welcome.axaml", StringComparison.Ordinal));
            if (overlay.IsHighlighting)
                highlighted.Add(Tour.Steps[k].Spot);
            window.MoveTour(TourMove.Next);
        }

        // Every card that points at something found it on screen.
        Assert.Equal(Tour.Steps.Count(s => s.Spot != TourSpot.None), highlighted.Count);
        Assert.Null(window.TourCard);
        Assert.False(overlay.IsVisible);
        Assert.Equal("Styria", window.Title);
        Assert.Empty(Examples());
        window.Close();
    }, CancellationToken.None);

    [Fact]
    public Task A_form_that_was_open_comes_back_and_a_panel_that_is_closed_gets_its_card_in_the_middle() =>
        PreviewTests.Session.Dispatch(async () =>
        {
            var folder = Directory.CreateTempSubdirectory("styria");
            var path = Path.Combine(folder.FullName, "mine.axaml");
            File.WriteAllText(path, "<StackPanel xmlns='https://github.com/avaloniaui'><Button /></StackPanel>");
            var window = new MainWindow(path) { Width = 1200, Height = 760 };
            window.Show();
            Dispatcher.UIThread.RunJobs();
            window.HidePanel("Events");
            Dispatcher.UIThread.RunJobs();
            var overlay = window.GetVisualDescendants().OfType<TourOverlay>().Single();

            await window.StartTour();
            var events = Tour.Steps.ToList().FindIndex(s => s.Spot == TourSpot.Events);
            for (var k = 0; k < events; k++)
                window.MoveTour(TourMove.Next);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(events, window.TourCard);
            Assert.False(overlay.IsHighlighting);

            window.MoveTour(TourMove.Finish);
            Assert.Null(window.TourCard);
            Assert.Contains("mine.axaml", window.Title!, StringComparison.Ordinal);
            Assert.Empty(Examples());
            Assert.False(window.IsPanelShown("Events"));
            window.Close();
            folder.Delete(true);
        }, CancellationToken.None);

    [Fact]
    public Task Closing_the_window_in_the_middle_of_the_tour_deletes_the_example() => PreviewTests.Session.Dispatch(async () =>
    {
        var window = new MainWindow(null) { Width = 1200, Height = 760 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        await window.StartTour();
        for (var k = 0; k < 3; k++)
            window.MoveTour(TourMove.Next);
        Assert.Single(Examples());
        window.Close();
        Assert.Empty(Examples());
    }, CancellationToken.None);

    [Fact]
    public Task The_tour_starts_by_itself_once_for_someone_new_and_not_when_a_file_is_asked_for() =>
        PreviewTests.Session.Dispatch(async () =>
        {
            var was = Preferences.Default;
            Preferences.Default = new Preferences(null);
            try
            {
                var asked = new MainWindow(null) { Width = 1200, Height = 760, TourAtStart = true };
                asked.Show();
                await Task.Delay(50);
                Dispatcher.UIThread.RunJobs();
                Assert.Equal(0, asked.TourCard);
                asked.MoveTour(TourMove.Finish);
                asked.Close();

                // Seen now, so a second start doesn't show it.
                var again = new MainWindow(null) { Width = 1200, Height = 760, TourAtStart = true };
                again.Show();
                await Task.Delay(50);
                Dispatcher.UIThread.RunJobs();
                Assert.Null(again.TourCard);
                again.Close();

                Preferences.Default = new Preferences(null);
                var plain = new MainWindow(null) { Width = 1200, Height = 760 };
                plain.Show();
                await Task.Delay(50);
                Dispatcher.UIThread.RunJobs();
                Assert.Null(plain.TourCard);
                plain.Close();
            }
            finally
            {
                Preferences.Default = was;
            }
        }, CancellationToken.None);

    [Fact]
    public void The_tour_seen_is_kept_with_the_theme()
    {
        var folder = Directory.CreateTempSubdirectory("styria");
        var file = Path.Combine(folder.FullName, "p.json");
        var saved = new Preferences(file) { Theme = AppTheme.Dark, TourSeen = true };
        saved.Save();
        var read = new Preferences(file);
        Assert.Equal((AppTheme.Dark, true), (read.Theme, read.TourSeen));
        File.WriteAllText(file, "{ not json");
        Assert.False(new Preferences(file).TourSeen);
        // A file from before the tour says nothing of it; one that says false is a request.
        File.WriteAllText(file, "{\"Theme\":\"Dark\"}");
        Assert.False(new Preferences(file).TourRecorded);
        File.WriteAllText(file, "{\"Theme\":\"Dark\",\"TourSeen\":false}");
        Assert.True(new Preferences(file).TourRecorded);
        folder.Delete(true);
    }

    [Fact]
    public Task Preferences_can_ask_for_the_tour_at_the_next_start_or_now() => PreviewTests.Session.Dispatch(() =>
    {
        static Button Press(Window window, string text) =>
            window.GetVisualDescendants().OfType<Button>().Single(b => b.Content as string == text);

        var preferences = new Preferences(null) { TourSeen = true };
        var window = new PreferencesWindow(preferences);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var box = window.GetVisualDescendants().OfType<CheckBox>().Single();
        Assert.Equal("Show the welcome tour when Styria starts", box.Content);
        Assert.False(box.IsChecked);
        box.IsChecked = true;
        Press(window, "OK").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.False(preferences.TourSeen);
        Assert.False(window.TourRequested);

        // Cancelling asks for nothing; the button asks for the tour now, and puts the dialog away.
        preferences.TourSeen = true;
        window = new PreferencesWindow(preferences);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        window.GetVisualDescendants().OfType<CheckBox>().Single().IsChecked = true;
        Press(window, "Cancel").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(preferences.TourSeen);

        window = new PreferencesWindow(preferences);
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var closed = false;
        window.Closed += (_, _) => closed = true;
        Press(window, "Show the welcome tour now").RaiseEvent(new Avalonia.Interactivity.RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
        Assert.True(window.TourRequested);
        Assert.True(closed);
    }, CancellationToken.None);
}
