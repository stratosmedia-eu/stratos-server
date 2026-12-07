// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Stun;

/// <summary>The fixed numbers of STUN (RFC 8489) that the relay and the peers use: Binding only.</summary>
public static class Stun
{
    /// <summary>The length of the STUN header in bytes.</summary>
    public const int HeaderBytes = 20;

    /// <summary>The magic cookie every RFC 8489 message carries after the length.</summary>
    public const uint MagicCookie = 0x2112A442;

    /// <summary>The length of a transaction ID in bytes.</summary>
    public const int TransactionIdBytes = 12;

    /// <summary>The largest datagram this code reads; anything bigger is not a Binding message worth an answer.</summary>
    public const int MaxDatagramBytes = 1280;

    /// <summary>The default UDP port of a STUN server.</summary>
    public const int DefaultPort = 3478;

    /// <summary>Message type: Binding request.</summary>
    public const ushort BindingRequest = 0x0001;

    /// <summary>Message type: Binding indication (never answered).</summary>
    public const ushort BindingIndication = 0x0011;

    /// <summary>Message type: Binding success response.</summary>
    public const ushort BindingSuccess = 0x0101;

    /// <summary>Message type: Binding error response.</summary>
    public const ushort BindingError = 0x0111;

    /// <summary>Attribute MAPPED-ADDRESS (the older, not XORed form).</summary>
    public const ushort MappedAddress = 0x0001;

    /// <summary>Attribute USERNAME.</summary>
    public const ushort Username = 0x0006;

    /// <summary>Attribute MESSAGE-INTEGRITY (HMAC-SHA1).</summary>
    public const ushort MessageIntegrity = 0x0008;

    /// <summary>Attribute ERROR-CODE.</summary>
    public const ushort ErrorCode = 0x0009;

    /// <summary>Attribute UNKNOWN-ATTRIBUTES.</summary>
    public const ushort UnknownAttributes = 0x000A;

    /// <summary>Attribute REALM.</summary>
    public const ushort Realm = 0x0014;

    /// <summary>Attribute NONCE.</summary>
    public const ushort Nonce = 0x0015;

    /// <summary>Attribute MESSAGE-INTEGRITY-SHA256.</summary>
    public const ushort MessageIntegritySha256 = 0x001C;

    /// <summary>Attribute PASSWORD-ALGORITHM.</summary>
    public const ushort PasswordAlgorithm = 0x001D;

    /// <summary>Attribute USERHASH.</summary>
    public const ushort UserHash = 0x001E;

    /// <summary>Attribute XOR-MAPPED-ADDRESS.</summary>
    public const ushort XorMappedAddress = 0x0020;

    /// <summary>Attribute PRIORITY (ICE, RFC 8445).</summary>
    public const ushort Priority = 0x0024;

    /// <summary>Attribute USE-CANDIDATE (ICE, RFC 8445).</summary>
    public const ushort UseCandidate = 0x0025;

    /// <summary>Attribute SOFTWARE. The relay never sends it.</summary>
    public const ushort Software = 0x8022;

    /// <summary>Attribute FINGERPRINT: a CRC-32 over the message before it, XORed with <see cref="FingerprintXor"/>.</summary>
    public const ushort Fingerprint = 0x8028;

    /// <summary>The value the FINGERPRINT CRC-32 is XORed with (<c>"STUN"</c>).</summary>
    public const uint FingerprintXor = 0x5354554E;

    /// <summary>
    /// Whether an attribute type is comprehension-required (below 0x8000) and known to this code, so a request that carries
    /// it is not refused as unknown. Authentication attributes are known but unused: the Binding responder needs no credentials.
    /// </summary>
    /// <param name="type">The attribute type.</param>
    /// <returns><c>true</c> when the type is optional or known.</returns>
    public static bool IsUnderstood(ushort type) =>
        type >= 0x8000 || type is MappedAddress or Username or MessageIntegrity or ErrorCode or UnknownAttributes or Realm
            or Nonce or MessageIntegritySha256 or PasswordAlgorithm or UserHash or XorMappedAddress or Priority or UseCandidate;
}
