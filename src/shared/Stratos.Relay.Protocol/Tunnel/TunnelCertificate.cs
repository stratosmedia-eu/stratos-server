// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Buffers.Binary;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>
/// The identity-bound certificates of the tunnel's TLS 1.3 (<c>TUNNEL.md</c> sections 4.2 to 4.4): a short-lived,
/// self-signed ECDSA P-256 certificate whose public key an Ed25519 identity key (the server's, or the device's) endorses in
/// a non-critical extension. The P-256 key lives in memory only; the identity key signs nothing but the fixed endorsement
/// transcript of a key made here.
/// </summary>
public static class TunnelCertificate
{
    /// <summary>The endorsement extension's OID: a UUID OID (ITU-T X.667) for <c>6012dd82-d7ec-4aa5-8eb4-1ff081a4f3e0</c>.</summary>
    public const string ExtensionOid = "2.25.127703841717814020683740231967988577248";

    /// <summary>The transcript label of a server's endorsement.</summary>
    public const string ServerLabel = "stratos-tunnel-server-cert-v1";

    /// <summary>The transcript label of a device's endorsement.</summary>
    public const string DeviceLabel = "stratos-tunnel-device-cert-v1";

    /// <summary>The endorsement's length: format, key, server ID, two times, signature.</summary>
    public const int EndorsementBytes = 129;

    /// <summary>The subject of every tunnel certificate.</summary>
    public const string SubjectName = "CN=stratos-tunnel";

    /// <summary>The longest validity a side makes for its own certificate (48 hours); it makes a new one every 24 hours.</summary>
    public static readonly TimeSpan MaxOwnValidity = TimeSpan.FromHours(48);

    /// <summary>The longest endorsement a side accepts from the other (seven days), so a stolen P-256 key is short-lived.</summary>
    public static readonly TimeSpan MaxEndorsedValidity = TimeSpan.FromDays(7);

    /// <summary>The clock skew allowed on both ends of the validity.</summary>
    public static readonly TimeSpan ClockSkew = TimeSpan.FromMinutes(5);

    private const byte Format = 0x01;
    private const int PublicKeyBytes = 32;
    private const int ServerIdBytes = 16;
    private const int SignatureBytes = 64;
    private const string P256Oid = "1.2.840.10045.3.1.7";

    /// <summary>The DER header of an OCTET STRING of 129 bytes: tag, long form with one length byte, the length.</summary>
    private static ReadOnlySpan<byte> OctetStringHeader => [0x04, 0x81, EndorsementBytes];

    /// <summary>Builds the endorsement transcript (<c>TUNNEL.md</c> section 4.2): each field after its 4-byte big-endian length.</summary>
    /// <param name="role">Whose certificate: it picks the label.</param>
    /// <param name="serverId">The server ID.</param>
    /// <param name="subjectPublicKeyInfoHash">SHA-256 of the certificate's DER <c>SubjectPublicKeyInfo</c>, 32 bytes.</param>
    /// <param name="notBeforeSeconds">Not before, seconds since the Unix epoch.</param>
    /// <param name="notAfterSeconds">Not after, seconds since the Unix epoch.</param>
    /// <returns>The transcript the identity key signs.</returns>
    /// <exception cref="ArgumentException">Thrown when the hash is not 32 bytes.</exception>
    public static byte[] BuildTranscript(TunnelCertificateRole role, Guid serverId, ReadOnlySpan<byte> subjectPublicKeyInfoHash, long notBeforeSeconds, long notAfterSeconds)
    {
        if (subjectPublicKeyInfoHash.Length != SHA256.HashSizeInBytes)
        {
            throw new ArgumentException("The hash must be 32 bytes.", nameof(subjectPublicKeyInfoHash));
        }

        ReadOnlySpan<byte> label = Encoding.ASCII.GetBytes(role == TunnelCertificateRole.Server ? ServerLabel : DeviceLabel);
        Span<byte> server = stackalloc byte[ServerIdBytes];
        serverId.TryWriteBytes(server, bigEndian: true, out _);
        Span<byte> notBefore = stackalloc byte[sizeof(long)];
        Span<byte> notAfter = stackalloc byte[sizeof(long)];
        BinaryPrimitives.WriteInt64BigEndian(notBefore, notBeforeSeconds);
        BinaryPrimitives.WriteInt64BigEndian(notAfter, notAfterSeconds);

        var transcript = new byte[(5 * sizeof(int)) + label.Length + ServerIdBytes + subjectPublicKeyInfoHash.Length + (2 * sizeof(long))];
        var position = 0;
        Append(transcript, ref position, label);
        Append(transcript, ref position, server);
        Append(transcript, ref position, subjectPublicKeyInfoHash);
        Append(transcript, ref position, notBefore);
        Append(transcript, ref position, notAfter);
        return transcript;
    }

    /// <summary>Makes an endorsed certificate with a fresh P-256 key, signing the endorsement with an NSec Ed25519 key.</summary>
    /// <param name="role">Whose certificate.</param>
    /// <param name="identityKey">The endorsing Ed25519 key (server identity or device key); only used to sign.</param>
    /// <param name="serverId">The server ID (the device's certificate names the server it was made for).</param>
    /// <param name="notBefore">The start of the validity; truncated to whole seconds.</param>
    /// <param name="notAfter">The end of the validity; truncated to whole seconds.</param>
    /// <returns>The certificate with its private key, in memory only. The caller disposes it.</returns>
    /// <exception cref="ArgumentException">Thrown when the key is not Ed25519 or the validity is empty or longer than seven days.</exception>
    public static X509Certificate2 Create(TunnelCertificateRole role, Key identityKey, Guid serverId, DateTimeOffset notBefore, DateTimeOffset notAfter)
    {
        ArgumentNullException.ThrowIfNull(identityKey);
        if (identityKey.Algorithm is not Ed25519)
        {
            throw new ArgumentException("The identity key must be an Ed25519 key.", nameof(identityKey));
        }

        return Create(role, identityKey.PublicKey.Export(KeyBlobFormat.RawPublicKey), transcript => SignatureAlgorithm.Ed25519.Sign(identityKey, transcript), serverId, notBefore, notAfter);
    }

    /// <summary>
    /// Makes an endorsed certificate with a fresh P-256 key, signing the endorsement through a delegate (for a key kept in
    /// a secure store or another Ed25519 library).
    /// </summary>
    /// <param name="role">Whose certificate.</param>
    /// <param name="identityPublicKey">The endorsing Ed25519 public key, 32 bytes.</param>
    /// <param name="sign">Signs the transcript with the matching private key and returns the 64-byte Ed25519 signature.</param>
    /// <param name="serverId">The server ID.</param>
    /// <param name="notBefore">The start of the validity; truncated to whole seconds.</param>
    /// <param name="notAfter">The end of the validity; truncated to whole seconds.</param>
    /// <returns>The certificate with its private key, in memory only. The caller disposes it.</returns>
    /// <exception cref="ArgumentException">
    /// Thrown when the key is not 32 bytes, the signature not 64 bytes, or the validity is empty or longer than seven days.
    /// </exception>
    public static X509Certificate2 Create(
        TunnelCertificateRole role,
        ReadOnlySpan<byte> identityPublicKey,
        Func<byte[], byte[]> sign,
        Guid serverId,
        DateTimeOffset notBefore,
        DateTimeOffset notAfter)
    {
        ArgumentNullException.ThrowIfNull(sign);
        if (identityPublicKey.Length != PublicKeyBytes)
        {
            throw new ArgumentException("The identity key must be 32 bytes.", nameof(identityPublicKey));
        }

        var notBeforeSeconds = notBefore.ToUnixTimeSeconds();
        var notAfterSeconds = notAfter.ToUnixTimeSeconds();
        if (notAfterSeconds <= notBeforeSeconds || notAfterSeconds - notBeforeSeconds > (long)MaxEndorsedValidity.TotalSeconds)
        {
            throw new ArgumentException("The validity must be longer than zero and at most seven days.", nameof(notAfter));
        }

        using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
        var transcript = BuildTranscript(role, serverId, SHA256.HashData(key.ExportSubjectPublicKeyInfo()), notBeforeSeconds, notAfterSeconds);
        var signature = sign(transcript);
        if (signature is not { Length: SignatureBytes })
        {
            throw new ArgumentException("The signer must return a 64-byte Ed25519 signature.", nameof(sign));
        }

        var value = new byte[OctetStringHeader.Length + EndorsementBytes];
        OctetStringHeader.CopyTo(value);
        var endorsement = value.AsSpan(OctetStringHeader.Length);
        endorsement[0] = Format;
        identityPublicKey.CopyTo(endorsement[1..]);
        serverId.TryWriteBytes(endorsement.Slice(1 + PublicKeyBytes, ServerIdBytes), bigEndian: true, out _);
        BinaryPrimitives.WriteInt64BigEndian(endorsement[49..], notBeforeSeconds);
        BinaryPrimitives.WriteInt64BigEndian(endorsement[57..], notAfterSeconds);
        signature.CopyTo(endorsement[65..]);

        var request = new CertificateRequest(new X500DistinguishedName(SubjectName), key, HashAlgorithmName.SHA256);
        request.CertificateExtensions.Add(new X509Extension(ExtensionOid, value, critical: false));

        // A random, positive 16-byte serial (TUNNEL.md 4.2).
        var serial = RandomNumberGenerator.GetBytes(16);
        serial[0] = (byte)((serial[0] & 0x7F) | 0x40);
        using var unkeyed = request.Create(
            request.SubjectName,
            X509SignatureGenerator.CreateForECDsa(key),
            DateTimeOffset.FromUnixTimeSeconds(notBeforeSeconds),
            DateTimeOffset.FromUnixTimeSeconds(notAfterSeconds),
            serial);
        return unkeyed.CopyWithPrivateKey(key);
    }

    /// <summary>Checks the other side's certificate against one pinned key: the device's check of the server (<c>TUNNEL.md</c> 4.4).</summary>
    /// <param name="certificate">The certificate the peer presented, or <c>null</c>.</param>
    /// <param name="chain">The chain the TLS stack built, or <c>null</c>; any certificate the peer sent besides the leaf fails check 1.</param>
    /// <param name="role">The role the certificate must have.</param>
    /// <param name="serverId">The server ID the endorsement must name.</param>
    /// <param name="pinnedKey">The Ed25519 public key that must have endorsed it, 32 bytes; compared in constant time.</param>
    /// <param name="now">The current time.</param>
    /// <returns><see cref="TunnelCertificateError.None"/>, or the first check that failed.</returns>
    public static TunnelCertificateError Check(X509Certificate? certificate, X509Chain? chain, TunnelCertificateRole role, Guid serverId, ReadOnlySpan<byte> pinnedKey, DateTimeOffset now)
    {
        var pinned = pinnedKey.ToArray();
        return Check(certificate, chain, role, serverId, key => CryptographicOperations.FixedTimeEquals(key, pinned), now, out _);
    }

    /// <summary>Checks the other side's certificate against a list of keys: the server's check of a device (<c>TUNNEL.md</c> 4.4).</summary>
    /// <param name="certificate">The certificate the peer presented, or <c>null</c>.</param>
    /// <param name="chain">The chain the TLS stack built, or <c>null</c>; any certificate the peer sent besides the leaf fails check 1.</param>
    /// <param name="role">The role the certificate must have.</param>
    /// <param name="serverId">The server ID the endorsement must name.</param>
    /// <param name="isAllowed">Whether a 32-byte endorsing key is one this side accepts.</param>
    /// <param name="now">The current time.</param>
    /// <param name="endorsingKey">The endorsing key when every check passed; otherwise <c>null</c>.</param>
    /// <returns><see cref="TunnelCertificateError.None"/>, or the first check that failed.</returns>
    public static TunnelCertificateError Check(
        X509Certificate? certificate,
        X509Chain? chain,
        TunnelCertificateRole role,
        Guid serverId,
        Func<byte[], bool> isAllowed,
        DateTimeOffset now,
        out byte[]? endorsingKey)
    {
        ArgumentNullException.ThrowIfNull(isAllowed);
        endorsingKey = null;
        if (certificate is null)
        {
            return TunnelCertificateError.WrongKey;
        }

        var owned = certificate is X509Certificate2 ? null : X509CertificateLoader.LoadCertificate(certificate.GetRawCertData());
        try
        {
            var error = CheckCore((X509Certificate2?)owned ?? (X509Certificate2)certificate, chain, role, serverId, isAllowed, now, out var key);
            endorsingKey = error == TunnelCertificateError.None ? key : null;
            return error;
        }
        finally
        {
            owned?.Dispose();
        }
    }

    private static TunnelCertificateError CheckCore(
        X509Certificate2 certificate,
        X509Chain? chain,
        TunnelCertificateRole role,
        Guid serverId,
        Func<byte[], bool> isAllowed,
        DateTimeOffset now,
        out byte[] endorsingKey)
    {
        endorsingKey = [];

        // 1. Exactly one certificate, with an ECDSA P-256 key.
        if (chain is not null && chain.ChainPolicy.ExtraStore.Any(extra => !extra.RawDataMemory.Span.SequenceEqual(certificate.RawDataMemory.Span)))
        {
            return TunnelCertificateError.WrongKey;
        }

        using (var key = certificate.GetECDsaPublicKey())
        {
            if (key is null || !string.Equals(key.ExportParameters(includePrivateParameters: false).Curve.Oid?.Value, P256Oid, StringComparison.Ordinal))
            {
                return TunnelCertificateError.WrongKey;
            }
        }

        // 2. The extension, once, well formed.
        X509Extension? extension = null;
        foreach (var each in certificate.Extensions)
        {
            if (string.Equals(each.Oid?.Value, ExtensionOid, StringComparison.Ordinal))
            {
                if (extension is not null)
                {
                    return TunnelCertificateError.NoEndorsement;
                }

                extension = each;
            }
        }

        if (extension?.RawData is not { Length: 3 + EndorsementBytes } value || !value.AsSpan(0, 3).SequenceEqual(OctetStringHeader) || value[3] != Format)
        {
            return TunnelCertificateError.NoEndorsement;
        }

        var endorsement = value.AsSpan(3);

        // 3. The endorsing key and the server ID.
        var identityKey = endorsement.Slice(1, PublicKeyBytes).ToArray();
        if (!isAllowed(identityKey))
        {
            return TunnelCertificateError.UnknownKey;
        }

        Span<byte> server = stackalloc byte[ServerIdBytes];
        serverId.TryWriteBytes(server, bigEndian: true, out _);
        if (!endorsement.Slice(1 + PublicKeyBytes, ServerIdBytes).SequenceEqual(server))
        {
            return TunnelCertificateError.WrongServer;
        }

        // 4. The signature, over a transcript built from the certificate's own public key.
        var notBeforeSeconds = BinaryPrimitives.ReadInt64BigEndian(endorsement[49..]);
        var notAfterSeconds = BinaryPrimitives.ReadInt64BigEndian(endorsement[57..]);
        var transcript = BuildTranscript(role, serverId, SHA256.HashData(certificate.PublicKey.ExportSubjectPublicKeyInfo()), notBeforeSeconds, notAfterSeconds);
        if (!NSec.Cryptography.PublicKey.TryImport(SignatureAlgorithm.Ed25519, identityKey, KeyBlobFormat.RawPublicKey, out var publicKey)
            || publicKey is null
            || !SignatureAlgorithm.Ed25519.Verify(publicKey, transcript, endorsement.Slice(65, SignatureBytes)))
        {
            return TunnelCertificateError.BadSignature;
        }

        // 5. The time: within the endorsed validity (with skew), at most seven days long, and the certificate says the same.
        var nowSeconds = now.ToUnixTimeSeconds();
        var skew = (long)ClockSkew.TotalSeconds;
        if (notAfterSeconds <= notBeforeSeconds
            || notAfterSeconds - notBeforeSeconds > (long)MaxEndorsedValidity.TotalSeconds
            || nowSeconds < notBeforeSeconds - skew
            || nowSeconds > notAfterSeconds + skew
            || new DateTimeOffset(certificate.NotBefore.ToUniversalTime()).ToUnixTimeSeconds() != notBeforeSeconds
            || new DateTimeOffset(certificate.NotAfter.ToUniversalTime()).ToUnixTimeSeconds() != notAfterSeconds)
        {
            return TunnelCertificateError.WrongTime;
        }

        endorsingKey = identityKey;
        return TunnelCertificateError.None;
    }

    private static void Append(Span<byte> transcript, ref int position, ReadOnlySpan<byte> field)
    {
        BinaryPrimitives.WriteUInt32BigEndian(transcript[position..], (uint)field.Length);
        position += sizeof(int);
        field.CopyTo(transcript[position..]);
        position += field.Length;
    }
}
