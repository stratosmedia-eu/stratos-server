// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>Whose identity a tunnel certificate carries (<c>TUNNEL.md</c> section 4.2); each role signs under its own label.</summary>
public enum TunnelCertificateRole
{
    /// <summary>The server's certificate, endorsed by its Ed25519 identity key (label <c>stratos-tunnel-server-cert-v1</c>).</summary>
    Server = 0,

    /// <summary>The device's certificate, endorsed by its device key (label <c>stratos-tunnel-device-cert-v1</c>).</summary>
    Device = 1,
}
