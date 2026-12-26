using System.Net;
using System.Text.Json;

namespace Styria.Code;

/// <summary>This record describes the latest release, as GitHub tells of it.</summary>
/// <param name="Version">The release's version.</param>
/// <param name="Notes">What is new in it, as plain text; may be empty.</param>
public sealed record Release(Version Version, string Notes);

/// <summary>This record is the answer to Help > Check for updates.</summary>
/// <param name="Release">The latest release, or null.</param>
/// <param name="Problem">Why there is no release, or null.</param>
/// <remarks>It is a release, or the reason there is none.</remarks>
public sealed record UpdateAnswer(Release? Release, string? Problem);

/// <summary>This class asks GitHub for the latest published release.</summary>
/// <remarks>
/// It asks only when the user chooses the menu item. Nothing about the user or their work is sent. It only
/// finds the release; <see cref="UpdateDownload"/> fetches its installer, and only when the user asks.
/// </remarks>
public static class UpdateCheck
{
    /// <summary>This constant is where GitHub tells of the latest release.</summary>
    /// <remarks>That is never a draft or a pre-release.</remarks>
    public const string Latest = "https://api.github.com/repos/CodeGator/Styria/releases/latest";

    /// <summary>This constant is the page of a release, less its tag.</summary>
    public const string Pages = "https://github.com/CodeGator/Styria/releases/tag/";

    private const int MostNotes = 600;
    private const long Limit = 1 << 20;

    // One client for the life of the program, so that connections are reused and the handler can be replaced in tests.
    private static readonly HttpClient Shared = new(new SocketsHttpHandler { PooledConnectionLifetime = TimeSpan.FromMinutes(5) })
    {
        Timeout = TimeSpan.FromSeconds(20),
    };

    /// <summary>This method makes the page of a release from its numbers.</summary>
    /// <param name="version">The release's version.</param>
    /// <returns>The address of the page.</returns>
    /// <remarks>That way nothing GitHub sent is opened as it stands.</remarks>
    public static string PageOf(Version version) => $"{Pages}v{version.ToString(3)}";

    /// <summary>This method reads a version such as 1.2.3, with or without a leading v.</summary>
    /// <param name="text">The text of the version.</param>
    /// <returns>The version, or null if it can't be read.</returns>
    /// <remarks>A pre-release or an odd name is not a version.</remarks>
    public static Version? ParseVersion(string? text)
    {
        if (text is null)
            return null;
        text = text.StartsWith('v') ? text[1..] : text;
        var plus = text.IndexOf('+');
        if (plus >= 0)
            text = text[..plus];
        var parts = text.Split('.');
        if (parts.Length != 3 || parts.Any(p => p.Length == 0 || !p.All(char.IsAsciiDigit)))
            return null;
        return int.TryParse(parts[0], out var major) && int.TryParse(parts[1], out var minor) && int.TryParse(parts[2], out var patch)
            ? new Version(major, minor, patch)
            : null;
    }

    /// <summary>This method tells whether a release is newer than the running version.</summary>
    /// <param name="release">The version of the release.</param>
    /// <param name="running">The version that is running.</param>
    /// <returns>True if the release is newer; otherwise, false.</returns>
    /// <remarks>
    /// The running version may have a fourth number, or none. A release has three, so only three are
    /// compared.
    /// </remarks>
    public static bool IsNewer(Version release, Version running) =>
        release > new Version(running.Major, running.Minor, Math.Max(running.Build, 0));

    /// <summary>This method reads the latest release from GitHub's reply.</summary>
    /// <param name="body">The body of the reply.</param>
    /// <returns>The release, or why there is none.</returns>
    public static UpdateAnswer Read(string body)
    {
        try
        {
            using var reply = JsonDocument.Parse(body);
            var root = reply.RootElement;
            var tag = root.TryGetProperty("tag_name", out var t) && t.ValueKind == JsonValueKind.String ? t.GetString() : null;
            var version = ParseVersion(tag);
            if (version is null)
                return new UpdateAnswer(null, "GitHub's reply named no version.");
            var text = root.TryGetProperty("body", out var b) && b.ValueKind == JsonValueKind.String ? b.GetString() ?? "" : "";
            return new UpdateAnswer(new Release(version, Notes(text)), null);
        }
        catch (JsonException)
        {
            return new UpdateAnswer(null, "GitHub's reply could not be read.");
        }
    }

    /// <summary>This method gives a release's notes, without the line GitHub adds.</summary>
    /// <param name="body">The release's notes.</param>
    /// <returns>The notes, tidied.</returns>
    /// <remarks>That line links to the list of changes.</remarks>
    public static string Notes(string body)
    {
        var kept = body.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => !l.StartsWith("**Full Changelog**", StringComparison.Ordinal));
        var notes = string.Join('\n', kept).Trim();
        if (notes.Length <= MostNotes)
            return notes;
        // Not between the two halves of a character made of two.
        var end = char.IsHighSurrogate(notes[MostNotes - 1]) ? MostNotes - 1 : MostNotes;
        return notes[..end];
    }

    /// <summary>This method asks a web address for the latest release.</summary>
    /// <param name="url">The address to ask.</param>
    /// <param name="client">What asks; the program's own if none is given.</param>
    /// <param name="cancel">Cancels the question.</param>
    /// <returns>The latest release, or why there is none.</returns>
    public static async Task<UpdateAnswer> AskAsync(string url, HttpClient? client = null, CancellationToken cancel = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, url);
        // GitHub refuses a request that does not say what is asking.
        request.Headers.UserAgent.ParseAdd("Styria");
        request.Headers.Accept.ParseAdd("application/vnd.github+json");
        try
        {
            using var reply = await (client ?? Shared).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
            switch (reply.StatusCode)
            {
                case HttpStatusCode.OK:
                    break;
                case HttpStatusCode.NotFound:
                    return new UpdateAnswer(null, "No published release was found.");
                case HttpStatusCode.Forbidden or HttpStatusCode.TooManyRequests:
                    return new UpdateAnswer(null, "GitHub is limiting how often it can be asked. Try again later.");
                default:
                    return new UpdateAnswer(null, $"GitHub answered with error {(int)reply.StatusCode}.");
            }
            if (reply.Content.Headers.ContentLength > Limit)
                return new UpdateAnswer(null, "GitHub's reply could not be read.");
            await using var stream = await reply.Content.ReadAsStreamAsync(cancel);
            // One byte more than is allowed: if it is there, the reply was too long, however it was sent.
            var buffer = System.Buffers.ArrayPool<byte>.Shared.Rent((int)Limit + 1);
            try
            {
                var read = await stream.ReadAtLeastAsync(buffer.AsMemory(0, (int)Limit + 1), (int)Limit + 1,
                    throwOnEndOfStream: false, cancel);
                return read > Limit
                    ? new UpdateAnswer(null, "GitHub's reply could not be read.")
                    : Read(System.Text.Encoding.UTF8.GetString(buffer, 0, read));
            }
            finally
            {
                System.Buffers.ArrayPool<byte>.Shared.Return(buffer);
            }
        }
        catch (HttpRequestException)
        {
            return new UpdateAnswer(null, "Styria could not reach GitHub. Check your internet connection.");
        }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
        {
            return new UpdateAnswer(null, "Styria could not reach GitHub. Check your internet connection.");
        }
    }
}
