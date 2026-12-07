// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using NSec.Cryptography;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The client's side of a connect request. Like <see cref="RelayRegistrationSigner"/> it signs nothing but a transcript it
/// builds itself, for the one relay it connected to and the one server it asks for; the answer carries public values only.
/// </summary>
public sealed class RelayConnectSigner
{
    private readonly Func<byte[], byte[]> _sign;
    private readonly string _expectedRelayId;
    private readonly TimeProvider _timeProvider;
    private readonly byte[] _publicKey;
    private readonly RelayAccessSecret? _accessSecret;

    /// <summary>Creates the signer for one connection to one relay.</summary>
    /// <param name="clientKey">The client's (device's) Ed25519 key. It is used, never exported.</param>
    /// <param name="expectedRelayId">The ID of the relay the client connected to: the host name it dialed and TLS verified.</param>
    /// <param name="timeProvider">The clock for the timestamp.</param>
    /// <param name="accessSecret">The shared secret when the relay is private (SMRS-04); <c>null</c> otherwise. Only its proof is sent.</param>
    /// <exception cref="ArgumentException">Thrown when the key is not Ed25519 or the relay ID is not valid.</exception>
    public RelayConnectSigner(Key clientKey, string expectedRelayId, TimeProvider timeProvider, RelayAccessSecret? accessSecret = null)
        : this(PublicKeyOf(clientKey), transcript => SignatureAlgorithm.Ed25519.Sign(clientKey, transcript), expectedRelayId, timeProvider, accessSecret)
    {
    }

    /// <summary>
    /// Creates the signer for a key that lives elsewhere (a client's secure store, another Ed25519 library): the signer
    /// builds the transcript and hands it to <paramref name="sign"/>, which returns the 64-byte signature.
    /// </summary>
    /// <param name="publicKey">The client's Ed25519 public key, 32 bytes.</param>
    /// <param name="sign">Signs a transcript with the matching private key and returns the 64-byte Ed25519 signature.</param>
    /// <param name="expectedRelayId">The ID of the relay the client connected to: the host name it dialed and TLS verified.</param>
    /// <param name="timeProvider">The clock for the timestamp.</param>
    /// <param name="accessSecret">The shared secret when the relay is private (SMRS-04); <c>null</c> otherwise. Only its proof is sent.</param>
    /// <exception cref="ArgumentException">Thrown when the key is not 32 bytes or the relay ID is not valid.</exception>
    public RelayConnectSigner(ReadOnlySpan<byte> publicKey, Func<byte[], byte[]> sign, string expectedRelayId, TimeProvider timeProvider, RelayAccessSecret? accessSecret = null)
    {
        ArgumentNullException.ThrowIfNull(sign);
        ArgumentNullException.ThrowIfNull(timeProvider);
        if (publicKey.Length != 32)
        {
            throw new ArgumentException("The client key must be 32 bytes.", nameof(publicKey));
        }

        if (!RelayIds.IsValid(expectedRelayId))
        {
            throw new ArgumentException("The relay ID is not valid.", nameof(expectedRelayId));
        }

        _sign = sign;
        _expectedRelayId = expectedRelayId;
        _timeProvider = timeProvider;
        _publicKey = publicKey.ToArray();
        _accessSecret = accessSecret;
    }

    private static byte[] PublicKeyOf(Key clientKey)
    {
        ArgumentNullException.ThrowIfNull(clientKey);
        if (clientKey.Algorithm != SignatureAlgorithm.Ed25519)
        {
            throw new ArgumentException("The client key must be an Ed25519 key.", nameof(clientKey));
        }

        return clientKey.PublicKey.Export(KeyBlobFormat.RawPublicKey);
    }

    /// <summary>Gets the client's public key, unpadded base64url: the value a server puts on its allowed list.</summary>
    public string PublicKey => RelayEncoding.Encode(_publicKey);

    /// <summary>
    /// Answers a relay's hello with a request for one server. A hello that names another relay, or whose nonce is not
    /// exactly <see cref="RelayProtocol.NonceBytes"/> canonical base64url bytes, gets no signature. When the hello asks for proof of work (at most
    /// <see cref="RelayProtocol.MaxPowBits"/>), the answer carries it; finding it takes about 2^bits hashes on this thread.
    /// </summary>
    /// <param name="hello">The relay's hello.</param>
    /// <param name="serverId">The server the client asks for.</param>
    /// <param name="answer">The request to send; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when the hello is refused; otherwise <c>null</c>.</param>
    /// <param name="cancellationToken">Token that ends the proof-of-work search.</param>
    /// <returns><c>true</c> when the hello was answered.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled during the proof of work.</exception>
    /// <exception cref="ArgumentException">Thrown when the server ID is empty.</exception>
    public bool TryAnswer(RelayHello hello, Guid serverId, [NotNullWhen(true)] out ClientConnect? answer, [NotNullWhen(false)] out RelayError? error, CancellationToken cancellationToken = default)
    {
        answer = null;
        if (!TrySign(RelayConnectTranscript.DomainLabel, hello, serverId, out var signed, out error, cancellationToken))
        {
            return false;
        }

        answer = new(serverId.ToString("D"), PublicKey, signed.TimestampMs, signed.Signature) { Pow = signed.Pow, Access = signed.Access };
        return true;
    }

    /// <summary>
    /// Answers the hello on a data connection with a request for a tunnel to one server (<c>TUNNEL.md</c> section 3.2): the
    /// same checks as <see cref="TryAnswer"/>, signed over the <see cref="Tunnel.RelayTunnelTranscript"/>.
    /// </summary>
    /// <param name="hello">The relay's hello on the data connection.</param>
    /// <param name="serverId">The server the device asks for.</param>
    /// <param name="answer">The request to send; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when the hello is refused; otherwise <c>null</c>.</param>
    /// <param name="cancellationToken">Token that ends the proof-of-work search.</param>
    /// <returns><c>true</c> when the hello was answered.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled during the proof of work.</exception>
    /// <exception cref="ArgumentException">Thrown when the server ID is empty.</exception>
    public bool TryAnswerTunnel(RelayHello hello, Guid serverId, [NotNullWhen(true)] out Tunnel.ClientTunnel? answer, [NotNullWhen(false)] out RelayError? error, CancellationToken cancellationToken = default)
    {
        answer = null;
        if (!TrySign(Tunnel.RelayTunnelTranscript.DomainLabel, hello, serverId, out var signed, out error, cancellationToken))
        {
            return false;
        }

        answer = new(serverId.ToString("D"), PublicKey, signed.TimestampMs, signed.Signature) { Pow = signed.Pow, Access = signed.Access };
        return true;
    }

    private bool TrySign(string label, RelayHello hello, Guid serverId, out (long TimestampMs, string Signature, string? Pow, string? Access) signed, [NotNullWhen(false)] out RelayError? error, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(hello);
        if (serverId == Guid.Empty)
        {
            throw new ArgumentException("The server ID must not be empty.", nameof(serverId));
        }

        signed = default;
        if (!string.Equals(hello.RelayId, _expectedRelayId, StringComparison.Ordinal))
        {
            error = new(RelayErrorCodes.WrongRelay, "The hello names another relay than the one the client connected to.");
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
        var transcript = RelayTranscript.Build(label, _expectedRelayId, nonce, serverId, _publicKey, timestampMs);
        var signature = _sign(transcript);
        if (signature is not { Length: 64 })
        {
            throw new InvalidOperationException("The signer must return a 64-byte Ed25519 signature.");
        }

        signed = (timestampMs, RelayEncoding.Encode(signature), pow, access);
        error = null;
        return true;
    }
}
