// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol;

/// <summary>
/// One connection's registration challenge. It answers once: the first <see cref="TryVerify"/> or
/// <see cref="TryVerifyConnect"/> uses it up, whatever the result, so a nonce can never be answered twice. Keep it with the connection that sent its hello; an answer that
/// arrives on another connection meets another nonce and fails.
/// </summary>
public sealed class RelayRegistrationChallenge
{
    private readonly string _relayId;
    private readonly byte[] _nonce;
    private readonly TimeProvider _timeProvider;
    private readonly long _issuedAt;
    private readonly TimeSpan _lifetime;
    private readonly int _powBits;
    private readonly RelayAccessSecret? _accessSecret;
    private int _used;

    internal RelayRegistrationChallenge(string relayId, byte[] nonce, TimeProvider timeProvider, TimeSpan lifetime, int powBits = 0, RelayAccessSecret? accessSecret = null)
    {
        _powBits = powBits;
        _accessSecret = accessSecret;
        _relayId = relayId;
        _nonce = nonce;
        _timeProvider = timeProvider;
        _issuedAt = timeProvider.GetTimestamp();
        _lifetime = lifetime;
        Hello = new(relayId, RelayEncoding.Encode(nonce)) { PowBits = powBits };
    }

    /// <summary>Gets the hello to send as the connection's first message.</summary>
    public RelayHello Hello { get; }

    /// <summary>Gets whether the challenge has expired.</summary>
    public bool IsExpired => _timeProvider.GetElapsedTime(_issuedAt) > _lifetime;

    /// <summary>
    /// Verifies the server's answer. Cheap checks run first (single use, expiry, field forms, a private relay's access proof,
    /// the proof of work, clock); the signature last, over the transcript built from this relay's own ID and this
    /// connection's own nonce, so a peer that has not done the work never costs the relay a signature check (SMRS-04).
    /// </summary>
    /// <param name="answer">The server's answer.</param>
    /// <param name="registration">The verified server ID and key; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the signature verifies; the caller still checks the key pin.</returns>
    public bool TryVerify(ServerRegister answer, [NotNullWhen(true)] out RelayRegistration? registration, [NotNullWhen(false)] out RelayError? error)
    {
        ArgumentNullException.ThrowIfNull(answer);
        registration = null;
        if (!TryVerifyCore(RelayRegistrationTranscript.DomainLabel, answer.ServerId, answer.PublicKey, answer.TimestampMs, answer.Signature, answer.Pow, answer.Access, out var serverId, out var publicKey, out error))
        {
            return false;
        }

        registration = new(serverId, publicKey);
        return true;
    }

    /// <summary>
    /// Verifies a client's answer, with the same checks and order as <see cref="TryVerify"/> over the
    /// <see cref="RelayConnectTranscript"/>. The challenge is used up by whichever answer comes first.
    /// </summary>
    /// <param name="answer">The client's answer.</param>
    /// <param name="request">The verified server ID and client key; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the signature verifies; the caller still checks that the server allows the key.</returns>
    public bool TryVerifyConnect(ClientConnect answer, [NotNullWhen(true)] out RelayConnectRequest? request, [NotNullWhen(false)] out RelayError? error)
    {
        ArgumentNullException.ThrowIfNull(answer);
        request = null;
        if (!TryVerifyCore(RelayConnectTranscript.DomainLabel, answer.ServerId, answer.PublicKey, answer.TimestampMs, answer.Signature, answer.Pow, answer.Access, out var serverId, out var clientKey, out error))
        {
            return false;
        }

        request = new(serverId, clientKey);
        return true;
    }

    /// <summary>
    /// Verifies a device's tunnel request (<c>TUNNEL.md</c> section 3.2), with the same checks and order as
    /// <see cref="TryVerifyConnect"/> over the <see cref="Tunnel.RelayTunnelTranscript"/>. The challenge is used up by
    /// whichever answer comes first.
    /// </summary>
    /// <param name="answer">The device's answer.</param>
    /// <param name="request">The verified server ID and device key; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the signature verifies; the caller still checks the server, the operator's switch and the key.</returns>
    public bool TryVerifyTunnel(Tunnel.ClientTunnel answer, [NotNullWhen(true)] out RelayConnectRequest? request, [NotNullWhen(false)] out RelayError? error)
    {
        ArgumentNullException.ThrowIfNull(answer);
        request = null;
        if (!TryVerifyCore(Tunnel.RelayTunnelTranscript.DomainLabel, answer.ServerId, answer.PublicKey, answer.TimestampMs, answer.Signature, answer.Pow, answer.Access, out var serverId, out var clientKey, out error))
        {
            return false;
        }

        request = new(serverId, clientKey);
        return true;
    }

    /// <summary>
    /// Checks a server's join on a data connection (<c>TUNNEL.md</c> section 3.5): single use, expiry, and on a private relay
    /// the access proof. No proof of work and no signature: the join secret, which the caller compares, is the proof.
    /// </summary>
    /// <param name="answer">The server's join.</param>
    /// <param name="error">The reason when refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the caller may go on to compare the join secret.</returns>
    public bool TryVerifyJoin(Tunnel.ServerJoin answer, [NotNullWhen(false)] out RelayError? error)
    {
        ArgumentNullException.ThrowIfNull(answer);
        if (Interlocked.Exchange(ref _used, 1) != 0)
        {
            error = new(RelayErrorCodes.RegistrationRefused, "The registration was refused.");
            return false;
        }

        if (IsExpired)
        {
            error = new(RelayErrorCodes.ChallengeExpired, "The registration challenge has expired.");
            return false;
        }

        byte[]? access = null;
        if (answer.Access is not null && !RelayEncoding.TryDecodeExact(answer.Access, RelayProtocol.AccessProofBytes, out access))
        {
            error = new(RelayErrorCodes.Malformed, "The registration is not valid.");
            return false;
        }

        if (_accessSecret is not null && !_accessSecret.Verify(_relayId, _nonce, access))
        {
            error = new(RelayErrorCodes.AccessRefused, "This relay is private.");
            return false;
        }

        error = null;
        return true;
    }

    private bool TryVerifyCore(
        string label,
        string serverIdText,
        string publicKeyText,
        long timestampMs,
        string signatureText,
        string? powText,
        string? accessText,
        out Guid serverId,
        [NotNullWhen(true)] out byte[]? publicKeyBytes,
        [NotNullWhen(false)] out RelayError? error)
    {
        publicKeyBytes = null;
        serverId = Guid.Empty;
        if (Interlocked.Exchange(ref _used, 1) != 0)
        {
            error = new(RelayErrorCodes.RegistrationRefused, "The registration was refused.");
            return false;
        }

        if (IsExpired)
        {
            error = new(RelayErrorCodes.ChallengeExpired, "The registration challenge has expired.");
            return false;
        }

        if (!TryParseServerId(serverIdText, out serverId)
            || !RelayEncoding.TryDecodeExact(publicKeyText, RelayRegistrationTranscript.PublicKeyBytes, out var keyBytes)
            || !RelayEncoding.TryDecodeExact(signatureText, SignatureAlgorithm.Ed25519.SignatureSize, out var signature))
        {
            error = new(RelayErrorCodes.Malformed, "The registration is not valid.");
            return false;
        }

        // The optional proofs: when present, in their exact forms.
        byte[]? pow = null;
        byte[]? access = null;
        if ((powText is not null && !RelayEncoding.TryDecodeExact(powText, RelayProtocol.PowNonceBytes, out pow))
            || (accessText is not null && !RelayEncoding.TryDecodeExact(accessText, RelayProtocol.AccessProofBytes, out access)))
        {
            error = new(RelayErrorCodes.Malformed, "The registration is not valid.");
            return false;
        }

        // A private relay does nothing else for a peer that does not know its secret (an HMAC, compared in constant time).
        if (_accessSecret is not null && !_accessSecret.Verify(_relayId, _nonce, access))
        {
            error = new(RelayErrorCodes.AccessRefused, "This relay is private.");
            return false;
        }

        // One hash, before the signature check it protects.
        if (_powBits > 0 && (pow is null || !RelayProofOfWork.Verify(_relayId, _nonce, _powBits, pow)))
        {
            error = new(RelayErrorCodes.PowRefused, "The proof of work is missing or too weak.");
            return false;
        }

        var nowMs = _timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        if (timestampMs < nowMs - RelayProtocol.MaxClockSkewMs || timestampMs > nowMs + RelayProtocol.MaxClockSkewMs)
        {
            error = new(RelayErrorCodes.ClockSkew, "The peer's clock is too far from the relay's.");
            return false;
        }

        var algorithm = SignatureAlgorithm.Ed25519;
        var transcript = RelayTranscript.Build(label, _relayId, _nonce, serverId, keyBytes, timestampMs);
        if (!PublicKey.TryImport(algorithm, keyBytes, KeyBlobFormat.RawPublicKey, out var publicKey) || publicKey is null
            || !algorithm.Verify(publicKey, transcript, signature))
        {
            error = new(RelayErrorCodes.RegistrationRefused, "The registration was refused.");
            return false;
        }

        publicKeyBytes = keyBytes;
        error = null;
        return true;
    }

    /// <summary>Parses a server ID: a UUID in its lowercase 36-character form, never the empty UUID.</summary>
    /// <param name="text">The received text.</param>
    /// <param name="serverId">The ID when the text is acceptable.</param>
    /// <returns><c>true</c> when the text is a server ID in its one accepted spelling.</returns>
    internal static bool TryParseServerId(string? text, out Guid serverId) => RelayServerIds.TryParse(text, out serverId);
}
