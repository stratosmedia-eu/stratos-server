// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;

namespace Stratos.Relay.Protocol.Authority;

/// <summary>
/// Checks a server certificate offline (SMRS-03.2): the authority's signature against the trusted keys, the server ID and key it
/// binds, the validity period, and the newest revocation list the caller holds.
/// </summary>
/// <param name="keys">The trusted authority keys.</param>
/// <param name="timeProvider">The clock.</param>
public sealed class RelayCertificateValidator(RelayAuthorityKeys keys, TimeProvider timeProvider)
{
    /// <summary>Checks a certificate for a server that proved it holds <paramref name="serverKey"/>.</summary>
    /// <param name="certificate">The certificate.</param>
    /// <param name="serverId">The server ID the server registered with.</param>
    /// <param name="serverKey">The 32-byte key the server signed its registration with.</param>
    /// <param name="revocations">The newest verified revocation list, or <c>null</c> when the caller has none.</param>
    /// <returns><see cref="RelayCertificateCheck.Valid"/>, or the first reason it is not.</returns>
    public RelayCertificateCheck Check(RelayCertificate certificate, Guid serverId, ReadOnlySpan<byte> serverKey, RelayRevocationList? revocations)
    {
        ArgumentNullException.ThrowIfNull(certificate);
        if (!keys.Verify(certificate.AuthorityKey.Span, certificate.GetTranscript(), certificate.Signature.Span))
        {
            return RelayCertificateCheck.Untrusted;
        }

        if (certificate.ServerId != serverId || !CryptographicOperations.FixedTimeEquals(certificate.ServerKey.Span, serverKey))
        {
            return RelayCertificateCheck.WrongServer;
        }

        var nowMs = timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        if (nowMs + RelayProtocol.MaxClockSkewMs < certificate.NotBeforeMs)
        {
            return RelayCertificateCheck.NotYetValid;
        }

        if (nowMs >= certificate.NotAfterMs)
        {
            return RelayCertificateCheck.Expired;
        }

        return revocations is not null && revocations.Contains(certificate.Serial.Span) ? RelayCertificateCheck.Revoked : RelayCertificateCheck.Valid;
    }
}
