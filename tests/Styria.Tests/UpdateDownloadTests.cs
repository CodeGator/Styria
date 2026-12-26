using System.Net;
using System.Security.Cryptography;
using System.Text;
using Styria.Code;

namespace Styria.Tests;

public class UpdateDownloadTests
{
    private const string Home = "http://stand-in.test/";
    private static readonly byte[] Installer = "not really an installer"u8.ToArray();
    private static readonly Version Nine = new(9, 1, 0);

    private static string Sum(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes));

    private static string Sums() => $"{Sum(Installer)}  Styria-9.1.0-x64.msi\n";

    // A stand-in for GitHub: what each address answers with.
    private sealed class Files(string home = Home) : HttpMessageHandler
    {
        private readonly Dictionary<string, (HttpStatusCode Status, byte[] Body, string? Location)> _answers = [];

        public List<string> Asked { get; } = [];

        public Files With(string path, byte[] body, HttpStatusCode status = HttpStatusCode.OK, string? location = null)
        {
            _answers[home + path] = (status, body, location);
            return this;
        }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var url = request.RequestUri!.AbsoluteUri;
            Asked.Add(url);
            if (!_answers.TryGetValue(url, out var answer))
                answer = (HttpStatusCode.NotFound, [], null);
            var reply = new HttpResponseMessage(answer.Status) { Content = new ByteArrayContent(answer.Body) };
            if (answer.Location is not null)
                reply.Headers.Location = new Uri(answer.Location, UriKind.RelativeOrAbsolute);
            return Task.FromResult(reply);
        }
    }

    private static Files Release() => new Files()
        .With("v9.1.0/SHA256SUMS.txt", Encoding.UTF8.GetBytes(Sums()))
        .With("v9.1.0/Styria-9.1.0-x64.msi", Installer);

    private static async Task<DownloadAnswer> Fetch(Files files, string? key = null, IProgress<(long, long)>? progress = null)
    {
        using var client = new HttpClient(files);
        return await UpdateDownload.FetchAsync(Home, strict: false, key, Nine, progress, client, CancellationToken.None);
    }

    [Fact]
    public async Task An_installer_that_matches_its_checksum_is_kept_in_a_folder_of_its_own()
    {
        var steps = new List<(long, long)>();
        var answer = await Fetch(Release(), progress: new Progress<(long, long)>(steps.Add));

        var ready = Assert.IsType<ReadyUpdate>(answer.Ready);
        try
        {
            Assert.Equal(Nine, ready.Version);
            Assert.Equal(Sum(Installer), ready.Sha256);
            Assert.Equal(Installer, await File.ReadAllBytesAsync(ready.Installer));
            Assert.Equal(ready.Folder, Path.GetDirectoryName(ready.Installer));
            Assert.StartsWith(UpdateDownload.FolderPrefix, Path.GetFileName(ready.Folder), StringComparison.Ordinal);
        }
        finally
        {
            UpdateDownload.Discard(ready.Folder);
        }

        Assert.False(Directory.Exists(ready.Folder));
    }

    [Fact]
    public async Task An_installer_that_does_not_match_leaves_nothing_behind()
    {
        var before = Directory.GetDirectories(Path.GetTempPath(), UpdateDownload.FolderPrefix + "*").Length;
        var files = Release().With("v9.1.0/Styria-9.1.0-x64.msi", "something else"u8.ToArray());

        var answer = await Fetch(files);

        Assert.Null(answer.Ready);
        Assert.Contains("does not match", answer.Problem, StringComparison.Ordinal);
        Assert.Equal(before, Directory.GetDirectories(Path.GetTempPath(), UpdateDownload.FolderPrefix + "*").Length);
    }

    [Fact]
    public async Task A_missing_or_unlisted_file_is_said_so()
    {
        var noSums = await Fetch(new Files().With("v9.1.0/Styria-9.1.0-x64.msi", Installer));
        Assert.Contains("missing a file", noSums.Problem, StringComparison.Ordinal);

        var unlisted = await Fetch(Release().With("v9.1.0/SHA256SUMS.txt", Encoding.UTF8.GetBytes($"{Sum(Installer)}  Other.msi\n")));
        Assert.Contains("does not list the installer", unlisted.Problem, StringComparison.Ordinal);

        var noInstaller = await Fetch(new Files().With("v9.1.0/SHA256SUMS.txt", Encoding.UTF8.GetBytes(Sums())));
        Assert.Contains("missing a file", noInstaller.Problem, StringComparison.Ordinal);

        var oversized = await Fetch(Release().With("v9.1.0/SHA256SUMS.txt", new byte[65 << 10]));
        Assert.Contains("could not be read", oversized.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_redirect_is_followed()
    {
        var files = new Files()
            .With("v9.1.0/SHA256SUMS.txt", Encoding.UTF8.GetBytes(Sums()))
            .With("v9.1.0/Styria-9.1.0-x64.msi", [], HttpStatusCode.Found, Home + "elsewhere/file.msi")
            .With("elsewhere/file.msi", Installer);

        var answer = await Fetch(files);

        Assert.NotNull(answer.Ready);
        UpdateDownload.Discard(answer.Ready.Folder);
    }

    [Theory]
    [InlineData("https://github.com/CodeGator/Styria/releases/download/v1.2.3/Styria-1.2.3-x64.msi", true)]
    [InlineData("https://release-assets.githubusercontent.com/github-production-release-asset/1234", true)]
    [InlineData("https://objects.githubusercontent.com/x?y=z", true)]
    [InlineData("http://github.com/CodeGator/Styria/releases/download/v1.2.3/a", false)]
    [InlineData("https://github.com/CodeGator/Styria/releases/download/../../../evil", false)]
    [InlineData("https://github.com/CodeGator/Styria/releases/download/%2e%2e/evil", false)]
    [InlineData("https://github.com/CodeGator/Other/releases/download/v1.2.3/a.msi", false)]
    [InlineData("https://evil.example/objects.githubusercontent.com", false)]
    [InlineData("https://objects.githubusercontent.com.evil.example/x", false)]
    [InlineData("file:///C:/evil.msi", false)]
    public void Only_this_repositorys_releases_and_githubs_file_servers_are_allowed(string url, bool allowed) =>
        Assert.Equal(allowed, UpdateDownload.Allowed(url));

    [Fact]
    public async Task A_download_that_leaves_github_is_stopped()
    {
        var files = new Files(UpdateDownload.Releases)
            .With("v9.1.0/SHA256SUMS.txt", [], HttpStatusCode.Found, "https://evil.example/SHA256SUMS.txt");
        using var client = new HttpClient(files);

        var answer = await UpdateDownload.FetchAsync(UpdateDownload.Releases, strict: true, null, Nine, null, client, CancellationToken.None);

        Assert.Null(answer.Ready);
        Assert.Contains("led away", answer.Problem, StringComparison.Ordinal);
        Assert.Equal(UpdateDownload.Releases + "v9.1.0/SHA256SUMS.txt", Assert.Single(files.Asked));
    }

    [Theory]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123  a.msi\n", "a.msi", "0123456789012345678901234567890123456789012345678901234567890123")]
    [InlineData("ABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCDEFABCD *a.msi\r\n", "a.msi", "abcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcdefabcd")]
    [InlineData("0123456789012345678901234567890123456789012345678901234567890123  a.msi\n", "b.msi", null)]
    [InlineData("not a sum  a.msi\n", "a.msi", null)]
    [InlineData("0123  a.msi\n", "a.msi", null)]
    [InlineData("", "a.msi", null)]
    public void A_checksum_is_found_by_the_files_name(string sums, string name, string? expected) =>
        Assert.Equal(expected, UpdateDownload.ChecksumFor(sums, name));

    [Fact]
    public async Task A_release_is_installed_only_if_its_checksums_carry_the_owners_signature()
    {
        var key = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "test-key.pub"));
        var other = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", "other-key.pub"));
        var signature = File.ReadAllBytes(Path.Combine(AppContext.BaseDirectory, "TestData", "SHA256SUMS.txt.minisig"));
        // The signature in the test data is on the checksums of "Angland-9.1.0-x64.msi", which this release does not have.
        var signed = Encoding.UTF8.GetBytes($"{Sum(Installer)}  Angland-9.1.0-x64.msi\n");
        Files Signed(byte[] sums, byte[] sig) => Release()
            .With("v9.1.0/SHA256SUMS.txt", sums)
            .With("v9.1.0/SHA256SUMS.txt.minisig", sig);

        var good = await Fetch(Signed(signed, signature), key);
        Assert.Contains("does not list the installer", good.Problem, StringComparison.Ordinal);

        var flipped = (byte[])signature.Clone();
        var at = Array.IndexOf(flipped, (byte)'\n') + 400;
        flipped[at] = flipped[at] == (byte)'A' ? (byte)'B' : (byte)'A';
        var changed = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(signed).Replace("110", "111", StringComparison.Ordinal));

        foreach (var (k, sums, sig, why) in new[]
        {
            (key, signed, flipped, "not signed by"),
            (key, changed, signature, "not signed by"),
            (other, signed, signature, "not signed by"),
            (key, signed, "not a signature"u8.ToArray(), "could not be read"),
            (key, signed, [], "could not be read"),
            (key, signed, new byte[40 << 10], "could not be read"),
            ("not a key", signed, signature, "not a valid key"),
            ("untrusted comment: x\nREPLACE_ME", signed, signature, "no update key"),
        })
        {
            var answer = await Fetch(Signed(sums, sig), k);
            Assert.Null(answer.Ready);
            Assert.True(answer.Problem!.Contains(why, StringComparison.Ordinal), $"{why}: {answer.Problem}");
            Assert.DoesNotContain("downloaded installer", answer.Problem, StringComparison.Ordinal);
        }

        var unsigned = await Fetch(Release(), key);
        Assert.Contains("is not signed", unsigned.Problem, StringComparison.Ordinal);
    }

    [Fact]
    public void The_key_built_in_is_a_real_key_or_the_placeholder_that_trusts_nothing()
    {
        var text = UpdateKey.Text;
        Assert.True(text.Contains("REPLACE_ME", StringComparison.Ordinal)
            || Minisign.Verify(text, [], "x") != SignatureResult.BadKey, text);
    }
}

public class UpdateInstallTests
{
    [Theory]
    [InlineData(@"C:\Program Files\Styria\Styria.App.exe", @"C:\Program Files\Styria", true)]
    [InlineData(@"c:\program files\styria\STYRIA.APP.EXE", @"C:\Program Files\Styria\", true)]
    [InlineData(@"C:\Program Files\Styria\Styria.App.exe", @"C:\Program Files\Other", false)]
    [InlineData(@"D:\work\Styria.App\bin\Debug\Styria.App.exe", @"C:\Program Files\Styria", false)]
    [InlineData(@"C:\Program Files\Styria\dotnet.exe", @"C:\Program Files\Styria", false)]
    [InlineData(@"C:\Program Files\Styria\Styria.App.exe", null, false)]
    [InlineData(@"C:\Program Files\Styria\Styria.App.exe", @"Program Files\Styria", false)]
    public void Only_the_program_the_installer_put_there_counts_as_installed(string program, string? folder, bool installed) =>
        Assert.Equal(installed, UpdateInstall.IsInstalled(program, folder));

    [Fact]
    public void A_report_is_read_back_and_a_bad_one_is_not()
    {
        var folder = Path.Combine(Path.GetTempPath(), UpdateDownload.FolderPrefix + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var path = Path.Combine(folder, "report.json");
            File.WriteAllText(path, """{"Version":"1.2.3","Outcome":"Installed","Why":"","Log":"x.log","Session":"C:\\a.axaml"}""");
            Assert.Equal(new UpdateReport("1.2.3", "Installed", "", "x.log", "C:\\a.axaml"), UpdateInstall.ReadReport(path));
            File.WriteAllText(path, "not json");
            Assert.Null(UpdateInstall.ReadReport(path));
            Assert.Null(UpdateInstall.ReadReport(Path.Combine(folder, "nothing.json")));

            // Only an update's own files are removed, and only from a folder an update made.
            File.WriteAllText(Path.Combine(folder, "report.json"), "{}");
            File.WriteAllText(Path.Combine(folder, "notes.txt"), "mine");
            UpdateInstall.Tidy(folder);
            Assert.True(File.Exists(Path.Combine(folder, "notes.txt")));
            Assert.False(File.Exists(path));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Fact]
    public void A_folder_that_is_not_an_updates_is_left_alone()
    {
        var folder = Path.Combine(Path.GetTempPath(), "tidy-test-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(folder);
        try
        {
            var msi = Path.Combine(folder, "keep.msi");
            File.WriteAllText(msi, "mine");
            UpdateInstall.Tidy(folder);
            Assert.True(File.Exists(msi));
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }
}
