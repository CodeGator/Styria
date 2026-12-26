using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Text;

namespace Styria.Code;

/// <summary>This enum is how a minisign signature check came out.</summary>
public enum SignatureResult
{
    /// <summary>This value means the text was signed by the owner of the key.</summary>
    Good,

    /// <summary>This value means the key is not a minisign public key this program can use.</summary>
    BadKey,

    /// <summary>This value means the signature file could not be read.</summary>
    BadSignature,

    /// <summary>This value means the signature was made with a different key.</summary>
    OtherKey,

    /// <summary>This value means the signature does not match the text.</summary>
    Forged,
}

/// <summary>This class checks signatures made by minisign 2, as a release's checksum file carries.</summary>
/// <remarks>
/// Only minisign 2's default algorithm is understood: SLH-DSA-SHA2-128s, a post-quantum signature that
/// covers the SHA-256 of the file and the signature's trusted comment. Anything else is refused.
/// </remarks>
public static class Minisign
{
    private static readonly byte[] Algorithm = "SL"u8.ToArray();
    private static readonly byte[] Context = "minisign"u8.ToArray();

    /// <summary>This method checks that a text was signed by the owner of a key.</summary>
    /// <param name="publicKey">The text of the key's file: a comment line, then the key.</param>
    /// <param name="data">The bytes that were signed.</param>
    /// <param name="signature">The text of the signature's file.</param>
    /// <returns>How the check came out.</returns>
    public static SignatureResult Verify(string publicKey, ReadOnlySpan<byte> data, string signature)
    {
        var lines = publicKey.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        if (lines.Length < 2 || Decode(lines[1]) is not { Length: 42 } key || !key.AsSpan(0, 2).SequenceEqual(Algorithm))
            return SignatureResult.BadKey;

        var parts = signature.Split('\n').Select(l => l.TrimEnd('\r')).ToArray();
        if (parts.Length < 3 || !parts[2].StartsWith("trusted comment: ", StringComparison.Ordinal)
            || Decode(parts[1]) is not { } body || body.Length != 10 + SlhDsaVerifier.SignatureBytes
            || !body.AsSpan(0, 2).SequenceEqual(Algorithm))
            return SignatureResult.BadSignature;
        if (!body.AsSpan(2, 8).SequenceEqual(key.AsSpan(2, 8)))
            return SignatureResult.OtherKey;

        var comment = Encoding.UTF8.GetBytes(parts[2]["trusted comment: ".Length..]);
        var message = SHA256.HashData(data).Concat(comment).ToArray();
        return SlhDsaVerifier.Verify(key.AsSpan(10, 32), message, Context, body.AsSpan(10))
            ? SignatureResult.Good
            : SignatureResult.Forged;
    }

    private static byte[]? Decode(string line)
    {
        try
        {
            return Convert.FromBase64String(line.Trim());
        }
        catch (FormatException)
        {
            return null;
        }
    }
}

/// <summary>This class checks SLH-DSA-SHA2-128s signatures (FIPS 205), and only checks them.</summary>
/// <remarks>
/// It is a port of the verifier in the minisign-verify crate. Every hash here is a plain SHA-256 of the
/// parts joined, which is what the standard's SHA-2 instance for the smallest security level asks for.
/// </remarks>
internal static class SlhDsaVerifier
{
    internal const int SignatureBytes = HashTreeOffset + Layers * XmssBytes;

    private const int N = 16;
    private const int Layers = 7;
    private const int XmssHeight = 9;
    private const int ForsTrees = 14;
    private const int ForsHeight = 12;
    private const int WotsChains = 35;
    private const int WotsMax = 15;
    private const int ForsBytes = (1 + ForsHeight) * N;
    private const int XmssBytes = (WotsChains + XmssHeight) * N;
    private const int HashTreeOffset = N + ForsTrees * ForsBytes;

    private const byte WotsHash = 0;
    private const byte WotsPublicKey = 1;
    private const byte Tree = 2;
    private const byte ForsTree = 3;
    private const byte ForsRoots = 4;

    /// <summary>This method checks a signature.</summary>
    /// <param name="key">The 32 bytes of the public key.</param>
    /// <param name="message">What was signed.</param>
    /// <param name="context">The context string the signer used.</param>
    /// <param name="signature">The signature.</param>
    /// <returns>True if the signature is good; otherwise, false.</returns>
    internal static bool Verify(ReadOnlySpan<byte> key, ReadOnlySpan<byte> message, ReadOnlySpan<byte> context, ReadOnlySpan<byte> signature)
    {
        if (key.Length != 2 * N || signature.Length != SignatureBytes || context.Length > 255)
            return false;
        var seed = key[..N].ToArray();
        var (leaves, tree, pair) = SelectKeys(signature[..N], key, context, message);

        var address = Address(0, tree);
        var forsAddress = WithType(address, ForsTree, pair);
        var roots = new byte[ForsTrees * N];
        for (var i = 0; i < ForsTrees; i++)
        {
            var part = signature.Slice(N + i * ForsBytes, ForsBytes);
            var leaf = Hash(seed, forsAddress, 0, leaves[i], part[..N]);
            RootFromPath(seed, leaf, forsAddress, leaves[i], part[N..]).CopyTo(roots, i * N);
        }

        var node = Hash(seed, WithType(address, ForsRoots, pair), 0, 0, roots);
        for (var layer = 0; layer < Layers; layer++)
        {
            var part = signature.Slice(HashTreeOffset + layer * XmssBytes, XmssBytes);
            var here = Address(layer, tree);
            var chains = part[..(WotsChains * N)].ToArray();
            var digits = Digits(node);
            var chainAddress = WithType(here, WotsHash, pair);
            for (var step = 0; step < WotsMax; step++)
            {
                for (var i = 0; i < WotsChains; i++)
                {
                    if (step >= digits[i])
                        Hash(seed, chainAddress, (uint)i, (uint)step, chains.AsSpan(i * N, N)).CopyTo(chains, i * N);
                }
            }

            node = Hash(seed, WithType(here, WotsPublicKey, pair), 0, 0, chains);
            node = RootFromPath(seed, node, WithType(here, Tree, 0), pair, part[(WotsChains * N)..]);
            pair = (uint)(tree & ((1UL << XmssHeight) - 1));
            tree >>= XmssHeight;
        }

        // All of it is public, so there is no need to compare in constant time.
        return node.AsSpan().SequenceEqual(key[N..]);
    }

    // The part of an address that does not change between hashes: layer, tree, type, key pair.
    private static byte[] Address(int layer, ulong tree)
    {
        var address = new byte[14];
        address[0] = (byte)layer;
        BinaryPrimitives.WriteUInt64BigEndian(address.AsSpan(1), tree);
        return address;
    }

    private static byte[] WithType(byte[] address, byte type, uint pair)
    {
        var copy = (byte[])address.Clone();
        copy[9] = type;
        BinaryPrimitives.WriteUInt32BigEndian(copy.AsSpan(10), pair);
        return copy;
    }

    // SHA-256 of the public seed padded to a block, the address, two numbers and the input; the first 16 bytes.
    private static byte[] Hash(byte[] seed, byte[] address, uint first, uint second, ReadOnlySpan<byte> input)
    {
        var buffer = new byte[64 + 22 + input.Length];
        seed.CopyTo(buffer, 0);
        address.CopyTo(buffer, 64);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(78), first);
        BinaryPrimitives.WriteUInt32BigEndian(buffer.AsSpan(82), second);
        input.CopyTo(buffer.AsSpan(86));
        return SHA256.HashData(buffer)[..N];
    }

    private static byte[] RootFromPath(byte[] seed, byte[] node, byte[] address, uint index, ReadOnlySpan<byte> path)
    {
        for (var z = 0; z < path.Length / N; z++)
        {
            var sibling = path.Slice(z * N, N);
            var pair = new byte[2 * N];
            if ((index & 1) == 1)
            {
                sibling.CopyTo(pair);
                node.CopyTo(pair, N);
            }
            else
            {
                node.CopyTo(pair, 0);
                sibling.CopyTo(pair.AsSpan(N));
            }

            index >>= 1;
            node = Hash(seed, address, (uint)z + 1, index, pair);
        }

        return node;
    }

    private static uint[] Digits(byte[] node)
    {
        var digits = new uint[WotsChains];
        uint checksum = 0;
        for (var i = 0; i < N; i++)
        {
            digits[2 * i] = (uint)(node[i] >> 4);
            digits[2 * i + 1] = (uint)(node[i] & 0x0f);
            checksum += 2 * WotsMax - digits[2 * i] - digits[2 * i + 1];
        }

        digits[2 * N] = (checksum >> 8) & 0x0f;
        digits[2 * N + 1] = (checksum >> 4) & 0x0f;
        digits[2 * N + 2] = checksum & 0x0f;
        return digits;
    }

    // Which leaf of each FORS tree is revealed, and which tree and key pair of the hypertree signed.
    private static (uint[] Leaves, ulong Tree, uint Pair) SelectKeys(ReadOnlySpan<byte> r, ReadOnlySpan<byte> key, ReadOnlySpan<byte> context, ReadOnlySpan<byte> message)
    {
        var inner = SHA256.HashData([.. r, .. key, 0, (byte)context.Length, .. context, .. message]);
        var digest = SHA256.HashData([.. r, .. key[..N], .. inner, 0, 0, 0, 0]);
        var leaves = new uint[ForsTrees];
        for (var i = 0; i < ForsTrees; i += 2)
        {
            var b = digest.AsSpan(i / 2 * 3);
            leaves[i] = ((uint)i << ForsHeight) | ((uint)b[0] << 4) | ((uint)b[1] >> 4);
            leaves[i + 1] = ((uint)(i + 1) << ForsHeight) | ((uint)(b[1] & 0x0f) << 8) | b[2];
        }

        var tree = BinaryPrimitives.ReadUInt64BigEndian(digest.AsSpan(20)) & ((1UL << ((Layers - 1) * XmssHeight)) - 1);
        var pair = (uint)(BinaryPrimitives.ReadUInt16BigEndian(digest.AsSpan(28)) & ((1 << XmssHeight) - 1));
        return (leaves, tree, pair);
    }
}
