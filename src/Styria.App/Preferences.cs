using System.Text.Json;
using System.Text.Json.Serialization;
using Avalonia;
using Avalonia.Styling;

namespace Styria.App;

/// <summary>This enum is the theme the designer itself wears.</summary>
public enum AppTheme
{
    /// <summary>This value follows the system's theme.</summary>
    System,

    /// <summary>This value is the light theme.</summary>
    Light,

    /// <summary>This value is the dark theme.</summary>
    Dark,
}

/// <summary>This class holds the user's choices about how the designer looks and works.</summary>
/// <remarks>They are kept between runs.</remarks>
public sealed class Preferences
{
    private const long MaxFileBytes = 1 << 16;
    private static readonly JsonSerializerOptions Json = new() { Converters = { new JsonStringEnumConverter() } };
    private readonly string? _file;
    private bool? _tourSeen;

    /// <summary>This property gets the user's own preferences.</summary>
    /// <remarks>Tests put some of theirs here.</remarks>
    public static Preferences Default { get; set; } = new(Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Styria", "preferences.json"));

    /// <summary>This property is the theme the designer wears.</summary>
    public AppTheme Theme { get; set; }

    /// <summary>This property tells whether the welcome tour has been shown.</summary>
    /// <remarks>It stops the tour from starting again unasked.</remarks>
    public bool TourSeen
    {
        get => _tourSeen ?? false;
        set => _tourSeen = value;
    }

    /// <summary>This property tells whether anyone has ever said if the tour was seen.</summary>
    public bool TourRecorded => _tourSeen is not null;

    /// <summary>This constructor reads the preferences from a file.</summary>
    /// <param name="file">Where the preferences are kept between runs, or null to keep them for this run only.</param>
    /// <remarks>If there are none that can be read, it uses the usual ones.</remarks>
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

    /// <summary>This method makes the application wear a theme.</summary>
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

    /// <summary>This method writes the preferences to their file, if they have one.</summary>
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
