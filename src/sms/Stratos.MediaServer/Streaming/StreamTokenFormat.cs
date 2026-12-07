// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers;
using System.Buffers.Binary;
using System.Buffers.Text;
using System.Text;
using Stratos.Core.Streaming;

namespace Stratos.MediaServer.Streaming;

/// <summary>
/// The wire form of a stream token (STR-01.2, PQ-04): <c>base64url(payload ‖ signature)</c>, 184 characters, URL-safe as it is.
/// </summary>
/// <remarks>
/// <para>
/// The payload is 74 bytes: a version byte (<c>2</c>) and an algorithm byte (<c>1</c> = Ed25519, D-39), then the item,
/// profile, device and sign-in IDs (16 bytes each, big endian, RFC 9562 order), then the expiry in Unix seconds (8 bytes,
/// big endian). The signature is over <see cref="Domain"/> followed by the payload: the prefix keeps a stream-token
/// signature from ever being valid for anything else the server key signs (a JWT signs <c>header.payload</c> text, which
/// never starts with it).
/// </para>
/// <para>
/// Version 1 (73 bytes, no algorithm byte, 183 characters) is still read: tokens issued before an upgrade keep working
/// until they expire. A token of any other version or algorithm is refused.
/// </para>
/// <para>A storage node can check the token offline with only the server's public key (ROADMAP NODE).</para>
/// </remarks>
internal static class StreamTokenFormat
{
    /// <summary>The version this code writes.</summary>
    public const byte Version = 2;

    /// <summary>The version before the algorithm byte, still read.</summary>
    public const byte LegacyVersion = 1;

    /// <summary>The algorithm ID of Ed25519.</summary>
    public const byte Ed25519Algorithm = 1;

    /// <summary>The bytes the signed message starts with.</summary>
    public static readonly byte[] Domain = Encoding.ASCII.GetBytes("stratos-stream-token\n");

    private const int GuidSize = 16;
    private const int BodySize = (4 * GuidSize) + sizeof(long);
    private const int SignatureSize = 64;

    /// <summary>Gets the length of a token in characters.</summary>
    public static int Length { get; } = Base64Url.GetEncodedLength(2 + BodySize + SignatureSize);

    /// <summary>Gets the length of a version-1 token in characters.</summary>
    public static int LegacyLength { get; } = Base64Url.GetEncodedLength(1 + BodySize + SignatureSize);

    /// <summary>Writes a token.</summary>
    /// <param name="grant">What it allows. The expiry is truncated to whole seconds.</param>
    /// <param name="sign">Signs a message with the server key.</param>
    /// <returns>The token.</returns>
    public static string Write(StreamGrant grant, Func<byte[], byte[]> sign)
    {
        var payload = new byte[2 + BodySize];
        payload[0] = Version;
        payload[1] = Ed25519Algorithm;
        WriteBody(payload.AsSpan(2), grant);

        var signature = sign(Signed(payload));
        if (signature.Length != SignatureSize)
        {
            throw new InvalidOperationException("The server key did not produce an Ed25519 signature.");
        }

        return Base64Url.EncodeToString([.. payload, .. signature]);
    }

    /// <summary>Reads a token and checks its signature.</summary>
    /// <param name="token">The token from the query.</param>
    /// <param name="verify">Checks a signature with the server key.</param>
    /// <returns>What it allows, or <see langword="null"/> when it is malformed, of an unknown version or algorithm, or not signed by this server.</returns>
    public static StreamGrant? Read(string token, Func<byte[], byte[], bool> verify)
    {
        int headerSize;
        if (token.Length == Length)
        {
            headerSize = 2;
        }
        else if (token.Length == LegacyLength)
        {
            headerSize = 1;
        }
        else
        {
            return null;
        }

        var size = headerSize + BodySize + SignatureSize;
        var bytes = new byte[size];
        if (Base64Url.DecodeFromChars(token, bytes, out _, out var written) != OperationStatus.Done || written != size)
        {
            return null;
        }

        var known = headerSize == 2
            ? bytes[0] == Version && bytes[1] == Ed25519Algorithm
            : bytes[0] == LegacyVersion;
        var payload = bytes[..(headerSize + BodySize)];
        if (!known || !verify(Signed(payload), bytes[(headerSize + BodySize)..]))
        {
            return null;
        }

        return ReadBody(payload.AsSpan(headerSize));
    }

    private static void WriteBody(Span<byte> body, StreamGrant grant)
    {
        grant.ItemId.TryWriteBytes(body[..GuidSize], bigEndian: true, out _);
        grant.ProfileId.TryWriteBytes(body.Slice(GuidSize, GuidSize), bigEndian: true, out _);
        grant.DeviceId.TryWriteBytes(body.Slice(2 * GuidSize, GuidSize), bigEndian: true, out _);
        grant.SignInId.TryWriteBytes(body.Slice(3 * GuidSize, GuidSize), bigEndian: true, out _);
        BinaryPrimitives.WriteInt64BigEndian(body[(4 * GuidSize)..], grant.ExpiresAt.ToUnixTimeSeconds());
    }

    private static StreamGrant? ReadBody(ReadOnlySpan<byte> body)
    {
        var seconds = BinaryPrimitives.ReadInt64BigEndian(body[(4 * GuidSize)..]);
        if (seconds < 0 || seconds > DateTimeOffset.MaxValue.ToUnixTimeSeconds())
        {
            return null;
        }

        return new StreamGrant(
            new Guid(body[..GuidSize], bigEndian: true),
            new Guid(body.Slice(GuidSize, GuidSize), bigEndian: true),
            new Guid(body.Slice(2 * GuidSize, GuidSize), bigEndian: true),
            new Guid(body.Slice(3 * GuidSize, GuidSize), bigEndian: true),
            DateTimeOffset.FromUnixTimeSeconds(seconds));
    }

    private static byte[] Signed(byte[] payload) => [.. Domain, .. payload];
}
