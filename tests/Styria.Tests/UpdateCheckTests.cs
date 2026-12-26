using System.Net;
using Styria.Code;

namespace Styria.Tests;

public class UpdateCheckTests
{
    [Theory]
    [InlineData("1.2.3", 1, 2, 3)]
    [InlineData("v0.10.0", 0, 10, 0)]
    [InlineData("v1.2.3+build.5", 1, 2, 3)]
    public void Versions_are_read(string text, int major, int minor, int patch) =>
        Assert.Equal(new Version(major, minor, patch), UpdateCheck.ParseVersion(text));

    [Theory]
    [InlineData("")]
    [InlineData("v")]
    [InlineData("1.2")]
    [InlineData("1.2.3.4")]
    [InlineData("1.2.x")]
    [InlineData("1.2.3-rc.1")]
    [InlineData("nightly")]
    [InlineData(null)]
    public void Odd_names_are_not_versions(string? text) => Assert.Null(UpdateCheck.ParseVersion(text));

    [Fact]
    public void A_reply_gives_the_version_and_the_notes_without_the_changelog_line()
    {
        var answer = UpdateCheck.Read("""{"tag_name":"v9.1.0","body":"Better wires.\r\n\r\n**Full Changelog**: https://example.com"}""");
        Assert.Equal(new Release(new Version(9, 1, 0), "Better wires."), answer.Release);
    }

    [Theory]
    [InlineData("<html>", "could not be read")]
    [InlineData("{}", "named no version")]
    [InlineData("""{"tag_name":"v9.0.0-rc.1"}""", "named no version")]
    public void A_bad_reply_says_why(string body, string why) => Assert.Contains(why, UpdateCheck.Read(body).Problem);

    [Fact]
    public void The_page_comes_from_the_numbers() =>
        Assert.Equal("https://github.com/CodeGator/Styria/releases/tag/v1.2.3", UpdateCheck.PageOf(new Version(1, 2, 3)));
}

public class UpdateCheckAskTests
{
    private sealed class Reply(Func<HttpRequestMessage, Task<HttpResponseMessage>> make) : HttpMessageHandler
    {
        public HttpRequestMessage? Seen { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            Seen = request;
            return make(request);
        }
    }

    private static Reply Says(HttpStatusCode code, string body = "") =>
        new(_ => Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) }));

    private static Task<UpdateAnswer> Ask(HttpMessageHandler handler, CancellationToken cancel = default) =>
        UpdateCheck.AskAsync("https://example.test/latest", new HttpClient(handler), cancel);

    [Fact]
    public async Task The_latest_release_is_read_and_the_request_says_what_asks()
    {
        var handler = Says(HttpStatusCode.OK, """{"tag_name":"v2.0.1","body":"New."}""");
        var answer = await Ask(handler);
        Assert.Equal(new Version(2, 0, 1), answer.Release?.Version);
        Assert.Contains("Styria", handler.Seen!.Headers.UserAgent.ToString());
    }

    [Theory]
    [InlineData(HttpStatusCode.NotFound, "No published release")]
    [InlineData(HttpStatusCode.Forbidden, "limiting")]
    [InlineData(HttpStatusCode.TooManyRequests, "limiting")]
    [InlineData(HttpStatusCode.InternalServerError, "error 500")]
    public async Task A_refusal_says_why(HttpStatusCode code, string why) =>
        Assert.Contains(why, (await Ask(Says(code))).Problem);

    [Fact]
    public async Task A_reply_over_the_limit_is_not_read()
    {
        var answer = await Ask(Says(HttpStatusCode.OK, new string('x', (1 << 20) + 10)));
        Assert.Null(answer.Release);
        Assert.Contains("could not be read", answer.Problem);
    }

    private sealed class Chunked(string text) : HttpContent
    {
        protected override Task SerializeToStreamAsync(Stream stream, TransportContext? context) =>
            stream.WriteAsync(System.Text.Encoding.UTF8.GetBytes(text)).AsTask();

        protected override bool TryComputeLength(out long length)
        {
            // As a reply sent in pieces: no length is known beforehand.
            length = 0;
            return false;
        }
    }

    private static Reply Streams(string text) =>
        new(_ => Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new Chunked(text) }));

    [Fact]
    public async Task A_reply_of_unknown_length_is_read_up_to_the_limit_and_no_further()
    {
        var json = """{"tag_name":"v3.0.0"}""";
        var exactly = json + new string(' ', (1 << 20) - json.Length);
        Assert.Equal(1 << 20, exactly.Length);
        Assert.Equal(new Version(3, 0, 0), (await Ask(Streams(exactly))).Release?.Version);

        var over = await Ask(Streams(exactly + " "));
        Assert.Null(over.Release);
        Assert.Contains("could not be read", over.Problem);
    }

    [Fact]
    public async Task A_network_failure_is_told_not_thrown()
    {
        var answer = await Ask(new Reply(_ => throw new HttpRequestException("down")));
        Assert.Contains("could not reach GitHub", answer.Problem);
    }

    [Fact]
    public async Task A_timeout_is_told_but_a_cancel_is_thrown()
    {
        var timeout = await Ask(new Reply(_ => throw new TaskCanceledException()));
        Assert.Contains("could not reach GitHub", timeout.Problem);

        using var cancelled = new CancellationTokenSource();
        await cancelled.CancelAsync();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            Ask(new Reply(_ => throw new TaskCanceledException()), cancelled.Token));
    }
}

public class UpdateNotesTests
{
    [Fact]
    public void Long_notes_are_cut_but_never_in_the_middle_of_a_character()
    {
        var text = new string('a', 599) + "😀" + "tail";
        var notes = UpdateCheck.Notes(text);
        Assert.Equal(599, notes.Length);
        Assert.All(notes, c => Assert.False(char.IsSurrogate(c)));

        var plain = UpdateCheck.Notes(new string('b', 700));
        Assert.Equal(600, plain.Length);
        Assert.Equal("short", UpdateCheck.Notes("short"));
    }
}

public class UpdateNewerTests
{
    [Theory]
    [InlineData("1.2.0", "1.2.0.0", false)]
    [InlineData("1.2.0", "1.2.0.7", false)]
    [InlineData("1.2.1", "1.2.0.7", true)]
    [InlineData("1.2.0", "1.2", false)]
    [InlineData("1.3.0", "1.2", true)]
    [InlineData("1.1.9", "1.2.0.0", false)]
    [InlineData("2.0.0", "1.9.9.9", true)]
    public void A_release_is_newer_only_if_its_three_numbers_are_higher(string release, string running, bool newer) =>
        Assert.Equal(newer, UpdateCheck.IsNewer(Version.Parse(release), Version.Parse(running)));
}
