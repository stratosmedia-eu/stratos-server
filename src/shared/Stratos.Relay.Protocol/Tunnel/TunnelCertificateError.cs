// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>Why a tunnel certificate failed the checks of <c>TUNNEL.md</c> section 4.4, in the order they run.</summary>
public enum TunnelCertificateError
{
    /// <summary>The certificate passed every check.</summary>
    None = 0,

    /// <summary>No certificate, more than one, or its key is not ECDSA P-256 (check 1).</summary>
    WrongKey = 1,

    /// <summary>The endorsement extension is missing, repeated, or not well formed (check 2).</summary>
    NoEndorsement = 2,

    /// <summary>The endorsing key is not the pinned one, or not on the allowed list (check 3).</summary>
    UnknownKey = 3,

    /// <summary>The endorsement names another server (check 3).</summary>
    WrongServer = 4,

    /// <summary>The Ed25519 signature does not verify over the certificate's own public key (check 4).</summary>
    BadSignature = 5,

    /// <summary>Outside its validity (with five minutes of clock skew), endorsed for longer than seven days, or its times differ from the endorsed ones (check 5).</summary>
    WrongTime = 6,
}
