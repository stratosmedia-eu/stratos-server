// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Diagnostics.CodeAnalysis;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>
/// A server certificate of the registration authority (SMRS-03, PROTOCOL.md section 13.2): it binds a server ID to the server's
/// Ed25519 key for a year. A fixed 177-byte form, unpadded base64url on the wire (236 characters); the authority signs the
/// certificate transcript, and anyone who trusts the authority's key checks it offline.
/// </summary>
public sealed class RelayCertificate
{
    /// <summary>The format version, the first byte.</summary>
    public const byte FormatVersion = 1;

    /// <summary>The domain label of the certificate transcript.</summary>
    public const string DomainLabel = "stratos-relay-certificate-v1";

    /// <summary>The length of a serial number.</summary>
    public const int SerialBytes = 16;

    /// <summary>The length of the binary form.</summary>
    public const int EncodedBytes = 1 + SerialBytes + 16 + 32 + 8 + 8 + 32 + 64;

    /// <summary>The longest validity a certificate may have; anything longer is refused as misissued.</summary>
    public static readonly TimeSpan MaxValidity = TimeSpan.FromDays(400);

    private RelayCertificate(byte[] serial, Guid serverId, byte[] serverKey, long notBeforeMs, long notAfterMs, byte[] authorityKey, byte[] signature)
    {
        Serial = serial;
        ServerId = serverId;
        ServerKey = serverKey;
        NotBeforeMs = notBeforeMs;
        NotAfterMs = notAfterMs;
        AuthorityKey = authorityKey;
        Signature = signature;
    }

    /// <summary>Gets the serial number: 16 random bytes, unique per certificate; revocation names it.</summary>
    public ReadOnlyMemory<byte> Serial { get; }

    /// <summary>Gets the server ID the certificate is for.</summary>
    public Guid ServerId { get; }

    /// <summary>Gets the server's Ed25519 public key, 32 bytes.</summary>
    public ReadOnlyMemory<byte> ServerKey { get; }

    /// <summary>Gets the start of the validity, milliseconds since the Unix epoch, UTC.</summary>
    public long NotBeforeMs { get; }

    /// <summary>Gets the end of the validity (exclusive), milliseconds since the Unix epoch, UTC.</summary>
    public long NotAfterMs { get; }

    /// <summary>Gets the public key of the authority that signed it, 32 bytes.</summary>
    public ReadOnlyMemory<byte> AuthorityKey { get; }

    /// <summary>Gets the authority's Ed25519 signature over the transcript, 64 bytes.</summary>
    public ReadOnlyMemory<byte> Signature { get; }

    /// <summary>Gets the serial number in its text form (unpadded base64url, 22 characters).</summary>
    public string SerialText => RelayEncoding.Encode(Serial.Span);

    /// <summary>Issues a certificate. Only the authority calls this; it is here so that the format has one implementation.</summary>
    /// <param name="authorityKey">The authority's Ed25519 private key.</param>
    /// <param name="serial">16 random bytes.</param>
    /// <param name="serverId">The server ID.</param>
    /// <param name="serverKey">The server's 32-byte public key.</param>
    /// <param name="notBeforeMs">The start of the validity.</param>
    /// <param name="notAfterMs">The end of the validity, after the start and at most <see cref="MaxValidity"/> later.</param>
    /// <returns>The signed certificate.</returns>
    /// <exception cref="ArgumentException">Thrown when a value is out of its form.</exception>
    public static RelayCertificate Issue(Key authorityKey, ReadOnlySpan<byte> serial, Guid serverId, ReadOnlySpan<byte> serverKey, long notBeforeMs, long notAfterMs)
    {
        ArgumentNullException.ThrowIfNull(authorityKey);
        if (authorityKey.Algorithm != SignatureAlgorithm.Ed25519 || serial.Length != SerialBytes || serverId == Guid.Empty
            || serverKey.Length != RelayRegistrationTranscript.PublicKeyBytes || !HasValidPeriod(notBeforeMs, notAfterMs))
        {
            throw new ArgumentException("A certificate value is out of its form.");
        }

        var authorityPublic = authorityKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        var transcript = BuildTranscript(authorityPublic, serial, serverId, serverKey, notBeforeMs, notAfterMs);
        var signature = SignatureAlgorithm.Ed25519.Sign(authorityKey, transcript);
        return new(serial.ToArray(), serverId, serverKey.ToArray(), notBeforeMs, notAfterMs, authorityPublic, signature);
    }

    /// <summary>Reads a certificate from its text form. Checks the form only; <see cref="RelayCertificateValidator"/> checks the rest.</summary>
    /// <param name="text">236 characters of unpadded base64url.</param>
    /// <param name="certificate">The certificate when the form is right; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the text is a certificate in its one canonical form.</returns>
    public static bool TryParse(string? text, [NotNullWhen(true)] out RelayCertificate? certificate)
    {
        certificate = null;
        if (!RelayEncoding.TryDecodeExact(text, EncodedBytes, out var bytes) || bytes[0] != FormatVersion)
        {
            return false;
        }

        var span = bytes.AsSpan(1);
        var serial = span[..SerialBytes].ToArray();
        span = span[SerialBytes..];
        var serverId = new Guid(span[..16], bigEndian: true);
        span = span[16..];
        var serverKey = span[..32].ToArray();
        span = span[32..];
        var notBefore = BinaryPrimitives.ReadInt64BigEndian(span);
        var notAfter = BinaryPrimitives.ReadInt64BigEndian(span[8..]);
        span = span[16..];
        var authorityKey = span[..32].ToArray();
        var signature = span[32..].ToArray();
        if (serverId == Guid.Empty || !HasValidPeriod(notBefore, notAfter))
        {
            return false;
        }

        certificate = new(serial, serverId, serverKey, notBefore, notAfter, authorityKey, signature);
        return true;
    }

    /// <summary>Writes the text form.</summary>
    /// <returns>236 characters of unpadded base64url.</returns>
    public string Encode()
    {
        var bytes = new byte[EncodedBytes];
        bytes[0] = FormatVersion;
        var span = bytes.AsSpan(1);
        Serial.Span.CopyTo(span);
        span = span[SerialBytes..];
        ServerId.TryWriteBytes(span, bigEndian: true, out _);
        span = span[16..];
        ServerKey.Span.CopyTo(span);
        span = span[32..];
        BinaryPrimitives.WriteInt64BigEndian(span, NotBeforeMs);
        BinaryPrimitives.WriteInt64BigEndian(span[8..], NotAfterMs);
        span = span[16..];
        AuthorityKey.Span.CopyTo(span);
        Signature.Span.CopyTo(span[32..]);
        return RelayEncoding.Encode(bytes);
    }

    /// <summary>Gets the bytes the authority signed.</summary>
    /// <returns>The certificate transcript.</returns>
    internal byte[] GetTranscript() => BuildTranscript(AuthorityKey.Span, Serial.Span, ServerId, ServerKey.Span, NotBeforeMs, NotAfterMs);

    private static bool HasValidPeriod(long notBeforeMs, long notAfterMs) =>
        notBeforeMs >= 0 && notAfterMs > notBeforeMs && notAfterMs - notBeforeMs <= (long)MaxValidity.TotalMilliseconds;

    private static byte[] BuildTranscript(ReadOnlySpan<byte> authorityKey, ReadOnlySpan<byte> serial, Guid serverId, ReadOnlySpan<byte> serverKey, long notBeforeMs, long notAfterMs) =>
        new AuthorityTranscript(DomainLabel).Add(authorityKey).Add(serial).Add(serverId).Add(serverKey).Add(notBeforeMs).Add(notAfterMs).ToArray();
}
