// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>
/// Relay to server, on the signaling connection (<see cref="TunnelMessageTypes.TunnelOpen"/>): a device whose key the server
/// allows asks for a tunnel. The server answers <see cref="TunnelRefuse"/>, or joins with <see cref="ServerJoin"/> on a data
/// connection of its own within the join timeout. The server still checks the key itself (the relay is not trusted).
/// </summary>
/// <param name="Tunnel">The tunnel ID (<see cref="TunnelIds"/>).</param>
/// <param name="ClientKey">The device key that signed <see cref="ClientTunnel"/>, 32 bytes, unpadded base64url.</param>
/// <param name="Join">The one-time join secret, 32 bytes, unpadded base64url.</param>
public sealed record TunnelOpen(
    [property: JsonPropertyName("tunnel"), JsonRequired] string Tunnel,
    [property: JsonPropertyName("clientKey"), JsonRequired] string ClientKey,
    [property: JsonPropertyName("join"), JsonRequired] string Join)
{
    /// <summary>Gets the type name only, so the join secret never reaches a log through <c>ToString</c>.</summary>
    /// <returns>The type name.</returns>
    public override string ToString() => nameof(TunnelOpen);

    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = TunnelMessageTypes.TunnelOpen;
}
