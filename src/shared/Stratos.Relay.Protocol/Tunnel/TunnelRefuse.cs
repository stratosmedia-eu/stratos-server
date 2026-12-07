// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>Server to relay, on the signaling connection (<see cref="TunnelMessageTypes.TunnelRefuse"/>): the server declines a tunnel.</summary>
/// <param name="Tunnel">The tunnel ID of the <see cref="TunnelOpen"/>.</param>
public sealed record TunnelRefuse(
    [property: JsonPropertyName("tunnel"), JsonRequired] string Tunnel)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = TunnelMessageTypes.TunnelRefuse;
}
