// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Relay.Protocol;

namespace Stratos.MediaServer.RelayTunnel;

/// <summary>
/// The server's relay connector (<c>Stratos:Relay</c>, PoC job P3, <c>TUNNEL.md</c> sections 6.2 and 7). Off unless
/// <see cref="Url"/> is set; tunnels need <see cref="AllowMediaRelay"/> and at least one key in <see cref="DeviceKeys"/> as well.
/// </summary>
public sealed class RelayTunnelOptions
{
    /// <summary>The configuration section.</summary>
    public const string SectionName = "Stratos:Relay";

    /// <summary>
    /// Gets or sets the relay's signaling endpoint, <c>wss://&lt;relay ID&gt;/relay</c>; empty turns the connector off. Plain
    /// <c>ws://</c> needs <see cref="AllowPlainWebSocket"/>.
    /// </summary>
    public string? Url { get; set; }

    /// <summary>
    /// Gets or sets the relay ID the server signs for, when it is not the host name of <see cref="Url"/> (a relay reached by
    /// its address during development). Empty: the host name of <see cref="Url"/>.
    /// </summary>
    public string? RelayId { get; set; }

    /// <summary>
    /// Gets or sets the SHA-256 of the relay certificate's <c>SubjectPublicKeyInfo</c>, unpadded base64url (43 characters),
    /// for a relay with a self-signed certificate. Set: only that key is accepted, whatever the chain says. Empty: the
    /// certificate must be valid for the relay's host name.
    /// </summary>
    public string? CertificatePin { get; set; }

    /// <summary>
    /// Gets or sets whether plain <c>ws://</c> is allowed (development only, logged as a warning at start). The tunnel
    /// content stays encrypted end to end, but the signaling (server ID, device keys, join secrets) is readable on the path.
    /// </summary>
    public bool AllowPlainWebSocket { get; set; }

    /// <summary>
    /// Gets or sets whether the owner allows this relay to carry the server's media (the D-32 media relay, <c>TUNNEL.md</c>
    /// 6.2). Off: the server uses the relay for connection help only and refuses every tunnel.
    /// </summary>
    public bool AllowMediaRelay { get; set; }

    /// <summary>
    /// Gets or sets the device keys that may open tunnels (Ed25519 public keys, unpadded base64url; the connect helper prints
    /// its own). The server checks them itself, at <c>tunnel.open</c> and in the device's certificate; the relay gets the
    /// list too, so it refuses strangers early.
    /// </summary>
    public string[] DeviceKeys { get; set; } = [];

    /// <summary>Gets or sets the shared secret of a private relay (SMRS-04), or empty for a public relay.</summary>
    public string? AccessSecret { get; set; }

    /// <summary>Gets or sets the most tunnels the server keeps open through this relay at once.</summary>
    public int MaxTunnels { get; set; } = 32;

    /// <summary>Gets or sets the most tunnels one device key may have open at once.</summary>
    public int MaxTunnelsPerDevice { get; set; } = 8;

    /// <summary>Gets or sets how long joining a tunnel and its TLS handshake may take, in seconds.</summary>
    public int HandshakeTimeoutSeconds { get; set; } = 10;

    /// <summary>Gets whether the connector runs.</summary>
    public bool IsConfigured => !string.IsNullOrWhiteSpace(Url);

    /// <summary>Gets the relay ID: <see cref="RelayId"/>, or the host name of <see cref="Url"/>.</summary>
    /// <returns>The relay ID, or <c>null</c> when neither gives one.</returns>
    public string? GetRelayId() =>
        !string.IsNullOrWhiteSpace(RelayId) ? RelayId
        : Uri.TryCreate(Url, UriKind.Absolute, out var uri) ? uri.IdnHost.ToLowerInvariant()
        : null;

    /// <summary>Gets the capabilities the owner allows on this relay.</summary>
    /// <returns>Connection help, plus the media relay when <see cref="AllowMediaRelay"/> is on.</returns>
    public IReadOnlySet<string> GetAllowedCapabilities() =>
        AllowMediaRelay
            ? new HashSet<string>(StringComparer.Ordinal) { RelayCapabilities.ConnectionHelp, RelayCapabilities.MediaRelay }
            : RelayCapabilities.Official;
}
