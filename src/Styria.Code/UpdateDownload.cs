using System.Net;
using System.Reflection;
using System.Security.Cryptography;

namespace Styria.Code;

/// <summary>This record is an installer that has arrived and matches its checksum.</summary>
/// <param name="Version">The version it installs.</param>
/// <param name="Folder">A folder made for this update, which holds the installer.</param>
/// <param name="Installer">The path of the installer.</param>
/// <param name="Sha256">The installer's SHA-256, in lower-case hexadecimal.</param>
public sealed record ReadyUpdate(Version Version, string Folder, string Installer, string Sha256);

/// <summary>This record is the answer to downloading an update.</summary>
/// <param name="Ready">The installer, or null.</param>
/// <param name="Problem">Why there is no installer, or null.</param>
/// <remarks>It is an installer, or the reason there is none.</remarks>
public sealed record DownloadAnswer(ReadyUpdate? Ready, string? Problem);

/// <summary>This class is the public key that a release's checksums must be signed with.</summary>
public static class UpdateKey
{
    /// <summary>This property gets the text of the key's file.</summary>
    /// <remarks>
    /// It is the public half of the owner's own key, which is not kept anywhere GitHub can reach. Until
    /// tools/sign-release.ps1 -Init has put the real one there, it is a placeholder that trusts nothing.
    /// </remarks>
    public static string Text { get; } = Read();

    private static string Read()
    {
        using var stream = typeof(UpdateKey).Assembly.GetManifestResourceStream("update-key.pub")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }
}

/// <summary>This class downloads a release's installer and checks it.</summary>
/// <remarks>
/// Everything comes over HTTPS from this repository's releases, and GitHub's redirects are followed only
/// to where it keeps release files. The checksum file must carry the owner's signature before anything
/// in it is believed, and the installer must match the checksum.
/// </remarks>
public static class UpdateDownload
{
    /// <summary>This constant is where this repository's release files are, less the tag and the name.</summary>
    public const string Releases = "https://github.com/CodeGator/Styria/releases/download/";

    /// <summary>This constant is what the folders made for updates are called, in the temporary files.</summary>
    public const string FolderPrefix = "styria-update-";

    private const string Checksums = "SHA256SUMS.txt";
    private const string SignatureFile = "SHA256SUMS.txt.minisig";
    private const int MostChecksums = 64 << 10;

    // minisign's default key is SLH-DSA, whose signatures are about 10 KB as text.
    private const int MostSignature = 32 << 10;
    private const long MostInstaller = 200L << 20;
    private static readonly string[] FileServers = ["release-assets.githubusercontent.com", "objects.githubusercontent.com"];

    private static readonly HttpClient Shared = new(new SocketsHttpHandler
    {
        // Each redirect is looked at before it is followed.
        AllowAutoRedirect = false,
        ConnectTimeout = TimeSpan.FromSeconds(20),
        PooledConnectionLifetime = TimeSpan.FromMinutes(5),
    })
    {
        Timeout = TimeSpan.FromMinutes(15),
    };

    /// <summary>This method makes the name of a release's installer.</summary>
    /// <param name="version">The release's version.</param>
    /// <returns>The file name.</returns>
    public static string InstallerName(Version version) => $"Styria-{version.ToString(3)}-x64.msi";

    /// <summary>This method downloads the installer of a release, and checks it.</summary>
    /// <param name="version">The release's version.</param>
    /// <param name="progress">Told how many bytes have arrived, and how many there are (0 until known).</param>
    /// <param name="cancel">Cancels the download.</param>
    /// <returns>The installer, or why there is none.</returns>
    public static Task<DownloadAnswer> FetchAsync(Version version, IProgress<(long Done, long Total)>? progress = null, CancellationToken cancel = default) =>
        FetchAsync(Releases, strict: true, UpdateKey.Text, version, progress, null, cancel);

    /// <summary>This method downloads the installer of a release from anywhere, and checks it.</summary>
    /// <param name="releases">Where the release files are, less the tag and the name.</param>
    /// <param name="strict">True for HTTPS and the allowed servers only; tests ask a stand-in without it.</param>
    /// <param name="key">The key the checksums must be signed with, or null for no check (tests only).</param>
    /// <param name="version">The release's version.</param>
    /// <param name="progress">Told how many bytes have arrived, and how many there are (0 until known).</param>
    /// <param name="client">What asks; the program's own if none is given.</param>
    /// <param name="cancel">Cancels the download.</param>
    /// <returns>The installer, or why there is none.</returns>
    internal static async Task<DownloadAnswer> FetchAsync(
        string releases, bool strict, string? key, Version version, IProgress<(long Done, long Total)>? progress,
        HttpClient? client, CancellationToken cancel)
    {
        var name = InstallerName(version);
        var tag = $"{releases}v{version.ToString(3)}/";
        client ??= Shared;
        try
        {
            var (sums, problem) = await ReadTextAsync(client, strict, tag + Checksums, MostChecksums,
                "The release's checksum file could not be read.", cancel);
            if (sums is null)
                return Fail(problem);

            // Before anything the checksums say is believed.
            if (key is not null)
            {
                var (signature, why) = await ReadTextAsync(client, strict, tag + SignatureFile, MostSignature,
                    "The release's signature could not be read.", cancel);
                if (signature is null)
                    return Fail(why!.Contains("missing a file", StringComparison.Ordinal)
                        ? $"This release is not signed, so Styria will not install it. ({SignatureFile})"
                        : why);
                if (Check(key, sums, signature) is { } refused)
                    return Fail(refused);
            }

            if (ChecksumFor(sums, name) is not { } expected)
                return Fail($"The release's checksum file does not list the installer. ({name})");

            var (reply, trouble) = await OpenAsync(client, strict, tag + name, cancel);
            if (reply is null)
                return Fail(trouble);
            using (reply)
            {
                var total = reply.Content.Headers.ContentLength ?? 0;
                progress?.Report((0, total));
                var folder = NewFolder();
                var installer = Path.Combine(folder, name);
                try
                {
                    var (sum, saved) = await SaveAsync(reply, installer, total, progress, cancel);
                    if (sum is null)
                    {
                        Discard(folder);
                        return Fail(saved);
                    }

                    if (sum != expected)
                    {
                        Discard(folder);
                        return Fail("The downloaded installer does not match the release's checksum, so it was deleted. "
                            + $"Nothing was installed.\nExpected {expected}\nReceived {sum}");
                    }

                    return new DownloadAnswer(new ReadyUpdate(version, folder, installer, expected), null);
                }
                catch
                {
                    // Whatever went wrong, nothing is left behind.
                    Discard(folder);
                    throw;
                }
            }
        }
        catch (HttpRequestException e)
        {
            return Fail($"The download could not be started. ({e.Message})");
        }
        catch (TaskCanceledException) when (!cancel.IsCancellationRequested)
        {
            return Fail("The download took too long.");
        }
        catch (IOException e)
        {
            return Fail($"The installer could not be saved. ({e.Message})");
        }
        catch (UnauthorizedAccessException e)
        {
            return Fail($"The installer could not be saved. ({e.Message})");
        }
    }

    /// <summary>This method deletes what an update put in its folder, and the folder if that leaves it empty.</summary>
    /// <param name="folder">The update's folder.</param>
    public static void Discard(string folder)
    {
        try
        {
            if (!Directory.Exists(folder))
                return;
            foreach (var file in Directory.EnumerateFiles(folder))
            {
                if (UpdateInstall.IsOurs(Path.GetFileName(file)))
                    File.Delete(file);
            }

            if (!Directory.EnumerateFileSystemEntries(folder).Any())
                Directory.Delete(folder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // What is left is deleted by a later start.
        }
    }

    /// <summary>This method tells whether an address is one of this repository's release files.</summary>
    /// <param name="url">The address.</param>
    /// <returns>True if it is, or a place GitHub sends a request for one; otherwise, false.</returns>
    internal static bool Allowed(string url)
    {
        if (url.StartsWith(Releases, StringComparison.Ordinal))
        {
            // Nothing that climbs out of the releases.
            var path = url.Split('?', '#')[0];
            return !path.Contains("..", StringComparison.Ordinal) && !path.Contains('%') && !path.Contains('\\');
        }

        if (!url.StartsWith("https://", StringComparison.Ordinal))
            return false;
        var server = url["https://".Length..].Split('/', '?', '#')[0];
        return FileServers.Contains(server);
    }

    /// <summary>This method finds the checksum a file has in the format of sha256sum.</summary>
    /// <param name="sums">The text of the checksum file.</param>
    /// <param name="name">The name of the file.</param>
    /// <returns>The checksum in lower case, or null if the file is not listed.</returns>
    internal static string? ChecksumFor(string sums, string name)
    {
        foreach (var line in sums.Split('\n'))
        {
            var text = line.TrimEnd();
            var space = text.IndexOf(' ', StringComparison.Ordinal);
            if (space != 64)
                continue;
            var sum = text[..64];
            var file = text[65..];
            file = file.Length > 0 && file[0] is ' ' or '*' ? file[1..] : file;
            if (file == name && sum.All(char.IsAsciiHexDigit))
                return sum.ToLowerInvariant();
        }

        return null;
    }

    private static DownloadAnswer Fail(string? problem) => new(null, problem ?? "The download failed.");

    // Checks that the signature is the owner of the key's on the checksums, so that they, and the installer
    // they vouch for, are what the owner released.
    private static string? Check(string key, string sums, string signature)
    {
        if (key.Contains("REPLACE_ME", StringComparison.Ordinal))
            return "This copy of Styria has no update key built in, so it cannot check an update and will not install one.";
        return Minisign.Verify(key, System.Text.Encoding.UTF8.GetBytes(sums), signature) switch
        {
            SignatureResult.Good => null,
            SignatureResult.BadKey => "The update key built into Styria is not a valid key.",
            SignatureResult.BadSignature => "The release's signature could not be read, so the update was not installed.",
            _ => "The release's checksums are not signed by Styria's owner, so the update was not installed.",
        };
    }

    private static string NewFolder()
    {
        var folder = Path.Combine(Path.GetTempPath(), FolderPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        return folder;
    }

    // Asks for an address, following redirects one at a time so that each can be looked at.
    private static async Task<(HttpResponseMessage? Reply, string? Problem)> OpenAsync(HttpClient client, bool strict, string url, CancellationToken cancel)
    {
        for (var hops = 0; hops < 5; hops++)
        {
            if (strict && !Allowed(url))
                return (null, $"The download led away from Styria's releases, so it was stopped.\n{url}");
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            request.Headers.UserAgent.ParseAdd("Styria");
            var reply = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
            switch ((int)reply.StatusCode)
            {
                case 200:
                    return (reply, null);
                case 301 or 302 or 303 or 307 or 308:
                    var next = reply.Headers.Location;
                    reply.Dispose();
                    if (next is null)
                        return (null, "GitHub redirected the download nowhere.");
                    url = next.IsAbsoluteUri ? next.AbsoluteUri : new Uri(new Uri(url), next).AbsoluteUri;
                    break;
                case 404:
                    reply.Dispose();
                    return (null, $"The release is missing a file.\n{url}");
                default:
                    var code = (int)reply.StatusCode;
                    reply.Dispose();
                    return (null, $"GitHub answered with error {code}.");
            }
        }

        return (null, "GitHub redirected the download too often.");
    }

    private static async Task<(string? Text, string? Problem)> ReadTextAsync(
        HttpClient client, bool strict, string url, int most, string unreadable, CancellationToken cancel)
    {
        var (reply, problem) = await OpenAsync(client, strict, url, cancel);
        if (reply is null)
            return (null, problem);
        using (reply)
        {
            await using var stream = await reply.Content.ReadAsStreamAsync(cancel);
            // One byte more than is allowed: if it is there, the file was too long, however it was sent.
            var buffer = new byte[most + 1];
            var read = await stream.ReadAtLeastAsync(buffer, buffer.Length, throwOnEndOfStream: false, cancel);
            return read > most ? (null, unreadable) : (System.Text.Encoding.UTF8.GetString(buffer, 0, read), null);
        }
    }

    // Writes the body to a file, giving its SHA-256.
    private static async Task<(string? Sum, string? Problem)> SaveAsync(
        HttpResponseMessage reply, string path, long total, IProgress<(long Done, long Total)>? progress, CancellationToken cancel)
    {
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using var from = await reply.Content.ReadAsStreamAsync(cancel);
        await using var to = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
        var buffer = new byte[64 << 10];
        long done = 0;
        int read;
        while ((read = await from.ReadAsync(buffer, cancel)) > 0)
        {
            done += read;
            if (done > MostInstaller)
                return (null, "The download is far larger than an installer.");
            hash.AppendData(buffer, 0, read);
            await to.WriteAsync(buffer.AsMemory(0, read), cancel);
            progress?.Report((done, total));
        }

        await to.FlushAsync(cancel);
        return (Convert.ToHexStringLower(hash.GetHashAndReset()), null);
    }
}
