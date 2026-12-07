// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSec.Cryptography;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>
/// The transcripts of the server's requests to the authority (section 13.5) and the helpers that sign them. The authority ID (its
/// host name, like a relay ID) is in every transcript, so a request signed for one authority cannot be replayed at another.
/// </summary>
public static class AuthorityRequestSigner
{
    /// <summary>The domain label of the registration transcript.</summary>
    public const string RegistrationLabel = "stratos-authority-register-v1";

    /// <summary>The domain label of the renewal transcript.</summary>
    public const string RenewalLabel = "stratos-authority-renew-v1";

    /// <summary>Builds the registration transcript.</summary>
    /// <param name="authorityId">The authority's host name.</param>
    /// <param name="serverId">The server ID.</param>
    /// <param name="publicKey">The server's 32-byte key.</param>
    /// <param name="email">The e-mail address exactly as sent.</param>
    /// <param name="timestampMs">The signing time.</param>
    /// <returns>The bytes the server signs.</returns>
    public static byte[] RegistrationTranscript(string authorityId, Guid serverId, ReadOnlySpan<byte> publicKey, string email, long timestampMs) =>
        new AuthorityTranscript(RegistrationLabel).Add(authorityId).Add(serverId).Add(publicKey).Add(email).Add(timestampMs).ToArray();

    /// <summary>Builds the renewal transcript.</summary>
    /// <param name="authorityId">The authority's host name.</param>
    /// <param name="currentSerial">The serial number of the current certificate.</param>
    /// <param name="serverId">The server ID.</param>
    /// <param name="newPublicKey">The key of the next certificate.</param>
    /// <param name="timestampMs">The signing time.</param>
    /// <returns>The bytes both keys sign.</returns>
    public static byte[] RenewalTranscript(string authorityId, ReadOnlySpan<byte> currentSerial, Guid serverId, ReadOnlySpan<byte> newPublicKey, long timestampMs) =>
        new AuthorityTranscript(RenewalLabel).Add(authorityId).Add(currentSerial).Add(serverId).Add(newPublicKey).Add(timestampMs).ToArray();

    /// <summary>Creates a signed registration request.</summary>
    /// <param name="serverKey">The server's Ed25519 key.</param>
    /// <param name="serverId">The server ID.</param>
    /// <param name="authorityId">The authority's host name.</param>
    /// <param name="email">The owner's e-mail address.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <returns>The request.</returns>
    public static AuthorityRegistrationRequest CreateRegistration(Key serverKey, Guid serverId, string authorityId, string email, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(serverKey);
        ArgumentNullException.ThrowIfNull(timeProvider);
        var publicKey = serverKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        var timestampMs = timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        var signature = SignatureAlgorithm.Ed25519.Sign(serverKey, RegistrationTranscript(authorityId, serverId, publicKey, email, timestampMs));
        return new(serverId.ToString("D"), RelayEncoding.Encode(publicKey), email, timestampMs, RelayEncoding.Encode(signature));
    }

    /// <summary>Creates a signed renewal request.</summary>
    /// <param name="currentKey">The key of the current certificate.</param>
    /// <param name="newKey">The key of the next certificate; may be the same key.</param>
    /// <param name="current">The current certificate.</param>
    /// <param name="authorityId">The authority's host name.</param>
    /// <param name="timeProvider">The clock.</param>
    /// <returns>The request.</returns>
    public static AuthorityRenewalRequest CreateRenewal(Key currentKey, Key newKey, RelayCertificate current, string authorityId, TimeProvider timeProvider)
    {
        ArgumentNullException.ThrowIfNull(currentKey);
        ArgumentNullException.ThrowIfNull(newKey);
        ArgumentNullException.ThrowIfNull(current);
        ArgumentNullException.ThrowIfNull(timeProvider);
        var newPublic = newKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        var timestampMs = timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        var transcript = RenewalTranscript(authorityId, current.Serial.Span, current.ServerId, newPublic, timestampMs);
        return new(
            current.Encode(),
            RelayEncoding.Encode(newPublic),
            timestampMs,
            RelayEncoding.Encode(SignatureAlgorithm.Ed25519.Sign(currentKey, transcript)),
            RelayEncoding.Encode(SignatureAlgorithm.Ed25519.Sign(newKey, transcript)));
    }
}
