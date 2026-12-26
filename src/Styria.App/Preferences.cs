using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Styling;

namespace Styria.App;

/// <summary>Which theme the designer itself wears.</summary>
public enum AppTheme
{
    /// <summary>Whichever the system uses.</summary>
    System,

    /// <summary>The light theme.</summary>
    Light,

    /// <summary>The dark theme.</summary>
    Dark,
}

/// <summary>What the user has chosen about how the designer looks and works, kept between runs.</summary>
public sealed class Preferences
{
    private const long MaxFileBytes = 1 << 16;
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly string? _file;
    private bool? _tourSeen;

    /// <summary>The user's own preferences; tests put some of theirs here.</summary>
    public static Preferences Default { get; set; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Styria", "preferences.json"));

    /// <summary>The theme the designer wears.</summary>
    public AppTheme Theme { get; set; }

    /// <summary>Whether the welcome tour has been shown, so that it isn't again unasked.</summary>
    public bool TourSeen
    {
        get => _tourSeen ?? false;
        set => _tourSeen = value;
    }

    /// <summary>Whether the user, or the program, has ever said if the tour has been seen.</summary>
    public bool TourRecorded => _tourSeen is not null;

    /// <summary>Reads the preferences in a file, or the usual ones if there are none that can be read.</summary>
    /// <param name="file">Where the preferences are kept between runs, or null to keep them for this run only.</param>
    public Preferences(string? file)
    {
        _file = file;
        try
        {
            if (file is not null && File.Exists(file) && new FileInfo(file).Length <= MaxFileBytes
                && JsonSerializer.Deserialize<Saved>(File.ReadAllBytes(file), Json) is { } saved
                && Enum.IsDefined(saved.Theme))
            {
                Theme = saved.Theme;
                _tourSeen = saved.TourSeen;
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            // Preferences that can't be read are the usual ones.
            Theme = AppTheme.System;
            _tourSeen = null;
        }
    }

    /// <summary>Has the application wear a theme.</summary>
    /// <param name="theme">The theme to wear.</param>
    public static void Apply(AppTheme theme)
    {
        if (Application.Current is { } app)
        {
            app.RequestedThemeVariant = theme switch
            {
                AppTheme.Light => ThemeVariant.Light,
                AppTheme.Dark => ThemeVariant.Dark,
                _ => ThemeVariant.Default,
            };
        }
    }

    /// <summary>Writes the preferences to their file, if they have one.</summary>
    /// <exception cref="IOException">The file could not be written.</exception>
    /// <exception cref="UnauthorizedAccessException">The file could not be written.</exception>
    public void Save()
    {
        if (_file is null)
            return;
        Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(_file))!);
        SafeFile.Write(_file, JsonSerializer.SerializeToUtf8Bytes(new Saved(Theme, _tourSeen), Json));
    }

    private sealed record Saved(AppTheme Theme, bool? TourSeen);
}
