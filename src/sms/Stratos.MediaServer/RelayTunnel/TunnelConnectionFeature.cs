// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// Marks a connection that came through a relay tunnel (<c>TUNNEL.md</c> section 7): remote whatever any address says,
/// never on the administration port, no forwarded headers trusted, no redirect to HTTPS (it is encrypted end to end).
/// </summary>
/// <param name="DeviceKey">The device key that endorsed the device's certificate (unpadded base64url).</param>
/// <param name="Target">The port the tunnel stands for.</param>
internal sealed record TunnelConnectionFeature(string DeviceKey, TunnelTarget Target)
{
    /// <summary>Hides the device key from logs that print features.</summary>
    /// <returns>The type name.</returns>
    public override string ToString() => nameof(TunnelConnectionFeature);
}
