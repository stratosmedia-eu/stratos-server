// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The server's side of the registration. It signs nothing but a registration transcript it builds itself, for the one
/// relay the server connected to: a hostile relay chooses only the 32 nonce bytes inside that fixed, domain-separated
/// structure, so it cannot make the server sign anything it could use elsewhere (another relay, a token, another format).
/// The answer carries public values only.
/// </summary>
public sealed class RelayRegistrationSigner
{
    private readonly Key _serverKey;
    private readonly Guid _serverId;
    private readonly string _expectedRelayId;
    private readonly TimeProvider _timeProvider;
    private readonly byte[] _publicKey;
    private readonly RelayAccessSecret? _accessSecret;
    private readonly string? _certificate;

    /// <summary>Creates the signer for one connection to one relay.</summary>
    /// <param name="serverKey">The server's Ed25519 identity key. It is used, never exported.</param>
    /// <param name="serverId">The server ID.</param>
    /// <param name="expectedRelayId">The ID of the relay the server connected to: the host name it dialed and TLS verified.</param>
    /// <param name="timeProvider">The clock for the timestamp.</param>
    /// <param name="accessSecret">The shared secret when the relay is private (SMRS-04); <c>null</c> otherwise. Only its proof is sent.</param>
    /// <param name="certificate">
    /// The server's certificate from the registration authority (section 13), sent with the answer; <c>null</c> sends none.
    /// </param>
    /// <exception cref="ArgumentException">Thrown when the key is not Ed25519, the server ID is empty, or the relay ID is not valid.</exception>
    public RelayRegistrationSigner(Key serverKey, Guid serverId, string expectedRelayId, TimeProvider timeProvider, RelayAccessSecret? accessSecret = null, Authority.RelayCertificate? certificate = null)
    {
        ArgumentNullException.ThrowIfNull(serverKey);
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (serverKey.Algorithm != SignatureAlgorithm.Ed25519)
        {
            throw new ArgumentException("The server key must be an Ed25519 key.", nameof(serverKey));
        }

        if (serverId == Guid.Empty)
        {
            throw new ArgumentException("The server ID must not be empty.", nameof(serverId));
        }

        if (!RelayIds.IsValid(expectedRelayId))
        {
            throw new ArgumentException("The relay ID is not valid.", nameof(expectedRelayId));
        }

        _serverKey = serverKey;
        _serverId = serverId;
        _expectedRelayId = expectedRelayId;
        _timeProvider = timeProvider;
        _publicKey = serverKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
        _accessSecret = accessSecret;
        _certificate = certificate?.Encode();
    }

    /// <summary>
    /// Answers a relay's hello. A hello that names another relay, or whose nonce is not exactly
    /// <see cref="RelayProtocol.NonceBytes"/> canonical base64url bytes, gets no signature. When the hello asks for proof of work (at most
    /// <see cref="RelayProtocol.MaxPowBits"/>), the answer carries it; finding it takes about 2^bits hashes on this thread.
    /// </summary>
    /// <param name="hello">The relay's hello.</param>
    /// <param name="answer">The registration to send; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when the hello is refused; otherwise <c>null</c>.</param>
    /// <param name="cancellationToken">Token that ends the proof-of-work search.</param>
    /// <returns><c>true</c> when the hello was answered.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled during the proof of work.</exception>
    public bool TryAnswer(RelayHello hello, [NotNullWhen(true)] out ServerRegister? answer, [NotNullWhen(false)] out RelayError? error, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(hello);
        answer = null;
        if (!string.Equals(hello.RelayId, _expectedRelayId, StringComparison.Ordinal))
        {
            error = new(RelayErrorCodes.WrongRelay, "The hello names another relay than the one the server connected to.");
            return false;
        }

        if (!RelayEncoding.TryDecodeExact(hello.Nonce, RelayProtocol.NonceBytes, out var nonce))
        {
            error = new(RelayErrorCodes.Malformed, "The hello is not valid.");
            return false;
        }

        if (hello.PowBits is < 0 or > RelayProtocol.MaxPowBits)
        {
            // A hostile relay must not make the peer spin: the protocol caps the difficulty.
            error = new(RelayErrorCodes.LimitExceeded, "The hello asks for more proof of work than the protocol allows.");
            return false;
        }

        var pow = hello.PowBits > 0 ? RelayEncoding.Encode(RelayProofOfWork.Solve(_expectedRelayId, nonce, hello.PowBits, cancellationToken)) : null;
        var access = _accessSecret is null ? null : RelayEncoding.Encode(_accessSecret.ComputeProof(_expectedRelayId, nonce));

        var timestampMs = _timeProvider.GetUtcNow().ToUnixTimeMilliseconds();
        var transcript = RelayRegistrationTranscript.Build(_expectedRelayId, nonce, _serverId, _publicKey, timestampMs);
        var signature = SignatureAlgorithm.Ed25519.Sign(_serverKey, transcript);
        answer = new(_serverId.ToString("D"), RelayEncoding.Encode(_publicKey), timestampMs, RelayEncoding.Encode(signature)) { Pow = pow, Access = access, Certificate = _certificate };
        error = null;
        return true;
    }
}
