// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>The fixed numbers of the relay protocol.</summary>
public static class RelayProtocol
{
    /// <summary>The protocol version this package speaks. A message with another version is refused.</summary>
    public const int Version = 1;

    /// <summary>
    /// The largest message in bytes, a header and the payload together (SMRS-01.1). A bigger message is refused
    /// before it is parsed, so a hostile peer cannot make a relay allocate for it.
    /// </summary>
    public const int MaxMessageBytes = 2048;

    /// <summary>The longest <see cref="RelayEnvelope.Type"/> in characters.</summary>
    public const int MaxTypeLength = 32;

    /// <summary>
    /// The WebSocket subprotocol of this version (<c>Sec-WebSocket-Protocol</c>). The version is chosen when the
    /// connection is opened: a peer offers the subprotocols it speaks and the relay picks one, or refuses the upgrade.
    /// </summary>
    public const string SubProtocol = "stratos-relay.v1";

    /// <summary>The length in bytes of the relay's registration nonce.</summary>
    public const int NonceBytes = 32;

    /// <summary>The longest time in milliseconds a registration challenge stays valid after the relay sent it.</summary>
    public const long MaxChallengeLifetimeMs = 30_000;

    /// <summary>
    /// How far in milliseconds the server's registration timestamp may be from the relay's clock, either way.
    /// The nonce gives the freshness; this only refuses a server whose clock is badly wrong.
    /// </summary>
    public const long MaxClockSkewMs = 300_000;

    /// <summary>The most client keys one <see cref="ServerClients"/> message may add and remove together.</summary>
    public const int MaxClientKeysPerMessage = 32;

    /// <summary>The most client keys one server may allow on one relay at a time.</summary>
    public const int MaxClientKeys = 1024;

    /// <summary>The most capabilities a <see cref="RelayWelcome"/> may list.</summary>
    public const int MaxCapabilities = 8;

    /// <summary>The deepest JSON nesting a message may have.</summary>
    public const int MaxJsonDepth = 8;

    /// <summary>The most candidates one <see cref="SignalOffer"/>, <see cref="SignalAnswer"/> or <see cref="SignalCandidates"/> may carry.</summary>
    public const int MaxCandidatesPerMessage = 8;

    /// <summary>How many <see cref="SignalCandidates"/> messages each side may send in one session.</summary>
    public const int MaxCandidateMessagesPerSide = 4;

    /// <summary>
    /// How long a session lives at most, in milliseconds, from the client's connect request. Hole punching takes seconds;
    /// after this the relay closes the session (<see cref="SessionCloseReasons.Expired"/>) and the client's connection.
    /// </summary>
    public const long SessionLifetimeMs = 60_000;

    /// <summary>
    /// The most sessions a server keeps open on one relay at once. The relay refuses a client past it
    /// (<see cref="RelayErrorCodes.LimitExceeded"/>), and <see cref="RelayServerConnection"/> closes any session past it
    /// itself, so a hostile relay cannot feed a server more.
    /// </summary>
    public const int MaxSessionsPerServer = 32;

    /// <summary>The most sessions one client key keeps open on one server at once (audit A7, L1).</summary>
    public const int MaxSessionsPerClient = 4;

    /// <summary>The seconds between WebSocket keep-alive pings, on the relay and in both helpers.</summary>
    public const int KeepAliveIntervalSeconds = 30;

    /// <summary>
    /// The seconds a WebSocket may go without any answer to a keep-alive ping before it is aborted, on the relay and in
    /// both helpers: a dead peer (power loss, a dropped route) is noticed in about a minute, not after the operating
    /// system's TCP timeout of some fifteen minutes (audit A7, M2).
    /// </summary>
    public const int KeepAliveTimeoutSeconds = 60;

    /// <summary>The longest delay in milliseconds a <see cref="PunchStart"/> may ask for.</summary>
    public const int MaxPunchDelayMs = 5_000;

    /// <summary>
    /// The highest proof-of-work difficulty, in leading zero bits, a <see cref="RelayHello"/> may ask for (SMRS-04). A peer
    /// refuses a hello above it, so a hostile relay cannot make it spin for long: 24 bits are about 16 million hashes, a few
    /// seconds on one core.
    /// </summary>
    public const int MaxPowBits = 24;

    /// <summary>The length in bytes of a proof-of-work answer (<see cref="RelayProofOfWork"/>).</summary>
    public const int PowNonceBytes = 8;

    /// <summary>The length in bytes of a private relay's access proof (<see cref="RelayAccessSecret"/>).</summary>
    public const int AccessProofBytes = 32;

    /// <summary>The fewest bytes (UTF-8) a private relay's shared secret may have.</summary>
    public const int MinAccessSecretBytes = 16;
}
