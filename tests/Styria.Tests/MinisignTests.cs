using System.Security.Cryptography;
using System.Text;
using Styria.Code;

namespace Styria.Tests;

public class MinisignTests
{
    // Made with minisign 2.0.1, as the real ones are, from keys made for these tests only and whose
    // secret halves were thrown away: test-key.pub signed the checksums of an installer that was
    // never real. other-key.pub signed nothing here.
    private static readonly string TestKey = Data("test-key.pub");
    private static readonly string OtherKey = Data("other-key.pub");
    private static readonly string Signature = Data("SHA256SUMS.txt.minisig");

    private static string Data(string name) => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "TestData", name));

    private static byte[] SignedSums()
    {
        var sum = Convert.ToHexStringLower(SHA256.HashData("not really an installer"u8));
        return Encoding.UTF8.GetBytes($"{sum}  Angland-9.1.0-x64.msi\n");
    }

    private static List<(string Id, bool Valid, byte[] Key, byte[] Message, byte[] Context, byte[] Signature)> Cases() =>
        [.. File.ReadLines(Path.Combine(AppContext.BaseDirectory, "TestData", "acvp-sigver.txt"))
            .Where(l => !l.StartsWith('#'))
            .Select(l => l.Split(' '))
            .Select(f => (f[0], f[1] == "1", Hex(f[2]), Hex(f[3]), Hex(f[4]), Hex(f[5])))];

    private static byte[] Hex(string text) => text == "-" ? [] : Convert.FromHexString(text);

    [Fact]
    public void The_standards_own_cases_come_out_as_it_says()
    {
        var cases = Cases();
        Assert.Equal(3, cases.Count);
        foreach (var c in cases)
            Assert.True(c.Valid == SlhDsaVerifier.Verify(c.Key, c.Message, c.Context, c.Signature), $"case {c.Id}");
    }

    [Fact]
    public void A_changed_input_is_refused()
    {
        var c = Cases().Single(x => x.Id == "258");
        Assert.True(SlhDsaVerifier.Verify(c.Key, c.Message, c.Context, c.Signature) == c.Valid);
        var message = (byte[])c.Message.Clone();
        message[0] ^= 1;
        var key = (byte[])c.Key.Clone();
        key[^1] ^= 1;
        Assert.False(SlhDsaVerifier.Verify(c.Key, message, c.Context, c.Signature));
        Assert.False(SlhDsaVerifier.Verify(c.Key, c.Message, [], c.Signature));
        Assert.False(SlhDsaVerifier.Verify(key, c.Message, c.Context, c.Signature));
        Assert.False(SlhDsaVerifier.Verify(c.Key, c.Message, c.Context, c.Signature.AsSpan(1)));
        foreach (var at in new[] { 0, 16, 32, 2928, SlhDsaVerifier.SignatureBytes - 1 })
        {
            var signature = (byte[])c.Signature.Clone();
            signature[at] ^= 1;
            Assert.False(SlhDsaVerifier.Verify(c.Key, c.Message, c.Context, signature), $"offset {at}");
        }
    }

    [Fact]
    public void What_minisign_wrote_is_accepted_with_the_line_endings_it_wrote_or_others()
    {
        Assert.Equal(SignatureResult.Good, Minisign.Verify(TestKey, SignedSums(), Signature));
        Assert.Equal(SignatureResult.Good,
            Minisign.Verify(TestKey.Replace("\r\n", "\n"), SignedSums(), Signature.Replace("\r\n", "\n")));
    }

    [Fact]
    public void Anything_else_is_refused_and_says_why()
    {
        var flipped = Signature.ToCharArray();
        var at = Signature.IndexOf('\n') + 400;
        flipped[at] = flipped[at] == 'A' ? 'B' : 'A';
        var changed = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(SignedSums()).Replace("110", "111", StringComparison.Ordinal));

        Assert.Equal(SignatureResult.Forged, Minisign.Verify(TestKey, SignedSums(), new string(flipped)));
        Assert.Equal(SignatureResult.Forged, Minisign.Verify(TestKey, changed, Signature));
        Assert.Equal(SignatureResult.OtherKey, Minisign.Verify(OtherKey, SignedSums(), Signature));
        Assert.Equal(SignatureResult.BadSignature, Minisign.Verify(TestKey, SignedSums(), "not a signature"));
        Assert.Equal(SignatureResult.BadSignature, Minisign.Verify(TestKey, SignedSums(), ""));
        Assert.Equal(SignatureResult.BadKey, Minisign.Verify("not a key", SignedSums(), Signature));
        Assert.Equal(SignatureResult.BadKey, Minisign.Verify("", SignedSums(), Signature));
    }
}
