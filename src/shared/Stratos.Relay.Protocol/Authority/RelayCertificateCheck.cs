// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Authority;

/// <summary>The outcome of checking a server certificate (<see cref="RelayCertificateValidator"/>).</summary>
public enum RelayCertificateCheck
{
    /// <summary>The certificate is valid for this server and key now.</summary>
    Valid,

    /// <summary>The authority key it names is not trusted, or its signature does not verify.</summary>
    Untrusted,

    /// <summary>It is for another server ID or another key than the one that registered.</summary>
    WrongServer,

    /// <summary>Its validity has not started yet (beyond the clock tolerance).</summary>
    NotYetValid,

    /// <summary>Its validity has ended.</summary>
    Expired,

    /// <summary>Its serial number is on the revocation list.</summary>
    Revoked,
}
