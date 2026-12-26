using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;

namespace Styria.App;

/// <summary>File > Preferences: what the user may choose about how the designer looks and works.</summary>
public sealed class PreferencesWindow : Window
{
    private static readonly (AppTheme Theme, string Name)[] Themes =
        [(AppTheme.System, "Same as the system"), (AppTheme.Light, "Light"), (AppTheme.Dark, "Dark")];

    private readonly Preferences _preferences;
    private readonly AppTheme _was;
    private readonly ComboBox _theme = new() { HorizontalAlignment = HorizontalAlignment.Stretch };
    private readonly TextBlock _problem = new() { Foreground = Brushes.IndianRed, TextWrapping = TextWrapping.Wrap };

    /// <summary>Makes the window.</summary>
    /// <param name="preferences">The preferences to show and change, or null for the user's own.</param>
    public PreferencesWindow(Preferences? preferences = null)
    {
        _preferences = preferences ?? Preferences.Default;
        _was = _preferences.Theme;
        Title = "Preferences";
        Icon = AppIcon.Icon;
        Width = 400;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        _theme.ItemsSource = Themes.Select(t => t.Name).ToList();
        _theme.SelectedIndex = Array.FindIndex(Themes, t => t.Theme == _was);
        // The theme is tried at once, so that the user sees it; Cancel puts it back.
        _theme.SelectionChanged += (_, _) => Preferences.Apply(Chosen);

        var ok = new Button { Content = "OK", IsDefault = true, MinWidth = 80 };
        ok.Click += (_, _) => Accept();
        var cancel = new Button { Content = "Cancel", IsCancel = true, MinWidth = 80 };
        cancel.Click += (_, _) => Close();
        var buttons = new StackPanel
        {
            Orientation = Orientation.Horizontal,
            Spacing = 8,
            HorizontalAlignment = HorizontalAlignment.Right,
            Children = { ok, cancel },
        };
        var label = new TextBlock { Text = "Theme", FontWeight = FontWeight.SemiBold };
        Content = new StackPanel
        {
            Margin = new Thickness(16),
            Spacing = 12,
            Children = { label, _theme, _problem, buttons },
        };
        KeyDown += (_, e) =>
        {
            if (e.Key == Key.Escape)
                Close();
        };
        // However it is closed, a theme that was not accepted goes.
        Closed += (_, _) => Preferences.Apply(_preferences.Theme);
    }

    private AppTheme Chosen => _theme.SelectedIndex >= 0 ? Themes[_theme.SelectedIndex].Theme : _was;

    private void Accept()
    {
        _preferences.Theme = Chosen;
        try
        {
            _preferences.Save();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept for this run, but not for the next.
            CrashLog.Write(e, "The preferences could not be saved");
            _problem.Text = $"The preferences could not be saved, so they are kept only until Styria closes: {e.Message}";
            return;
        }

        Close();
    }
}
