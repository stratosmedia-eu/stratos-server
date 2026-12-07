// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>The error codes a peer may answer with. A code never changes its meaning (api-conventions.md, Capabilities).</summary>
public static class RelayErrorCodes
{
    /// <summary>The message is not valid JSON, or a required field is missing or has the wrong type.</summary>
    public const string Malformed = "malformed";

    /// <summary>The message is larger than <see cref="RelayProtocol.MaxMessageBytes"/>.</summary>
    public const string TooLarge = "too_large";

    /// <summary>The message names a protocol version this peer does not speak.</summary>
    public const string UnsupportedVersion = "unsupported_version";

    /// <summary>The message is valid but not one this peer expects now (wrong type for the connection's state).</summary>
    public const string UnexpectedMessage = "unexpected_message";

    /// <summary>
    /// The registration was refused: the signature does not verify for this relay and this connection's nonce, or the
    /// challenge was already answered. The relay does not say which, so the answer teaches an attacker nothing.
    /// </summary>
    public const string RegistrationRefused = "registration_refused";

    /// <summary>The registration came after the challenge expired (<see cref="RelayProtocol.MaxChallengeLifetimeMs"/>).</summary>
    public const string ChallengeExpired = "challenge_expired";

    /// <summary>The server's timestamp is further from the relay's clock than <see cref="RelayProtocol.MaxClockSkewMs"/>.</summary>
    public const string ClockSkew = "clock_skew";

    /// <summary>
    /// The server ID is pinned to another public key on this relay. The relay's operator must reset the pin before the
    /// server can register with a new key.
    /// </summary>
    public const string KeyMismatch = "key_mismatch";

    /// <summary>The server refused the hello: it names another relay than the one the server connected to.</summary>
    public const string WrongRelay = "wrong_relay";

    /// <summary>A capability name this protocol version does not define. It is refused, never silently accepted.</summary>
    public const string UnknownCapability = "unknown_capability";

    /// <summary>A limit of this version or relay was passed (a list's length, a rate, the sessions of a server).</summary>
    public const string LimitExceeded = "limit_exceeded";

    /// <summary>
    /// The client asked for a server that is not registered on this relay, or that does not allow the client's key. One
    /// code for both, so a stranger cannot learn whether a server uses this relay.
    /// </summary>
    public const string NotAvailable = "not_available";

    /// <summary>The server registered again on another connection; this older one is closed.</summary>
    public const string Replaced = "replaced";

    /// <summary>
    /// (Relay to peer) the relay is private and the answer carries no access proof, or a wrong one (SMRS-04). Checked before
    /// any other work for the peer.
    /// </summary>
    public const string AccessRefused = "access_refused";

    /// <summary>(Relay to peer) the answer carries no proof of work, or one that misses the hello's difficulty (SMRS-04).</summary>
    public const string PowRefused = "pow_refused";

    /// <summary>
    /// (Relay to server) the relay trusts a registration authority and the registration has no certificate, or one that is
    /// expired, revoked, for another server or key, or from an authority the relay does not trust (section 13.6).
    /// </summary>
    public const string CertificateRefused = "certificate_refused";

    private static readonly HashSet<string> Known = new(StringComparer.Ordinal)
    {
        Malformed, TooLarge, UnsupportedVersion, UnexpectedMessage, RegistrationRefused, ChallengeExpired, ClockSkew,
        KeyMismatch, WrongRelay, UnknownCapability, LimitExceeded, NotAvailable, Replaced, AccessRefused, PowRefused,
        CertificateRefused,
    };

    /// <summary>
    /// Maps a code a peer sent to one this version knows. A relay is not trusted (D-32), so its free text never reaches a
    /// caller's UI or log as a code; an unknown one reads as <see cref="UnexpectedMessage"/>.
    /// </summary>
    /// <param name="code">The code from the peer's <see cref="RelayErrorMessage"/>.</param>
    /// <returns>The same code when known; otherwise <see cref="UnexpectedMessage"/>.</returns>
    public static string Normalize(string? code) => code is not null && Known.Contains(code) ? code : UnexpectedMessage;
}
