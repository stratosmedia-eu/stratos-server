// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>Relay to both data connections (<see cref="TunnelMessageTypes.TunnelReady"/>): the ends are paired, the byte phase starts.</summary>
/// <param name="Tunnel">The tunnel ID.</param>
public sealed record TunnelReady(
    [property: JsonPropertyName("tunnel"), JsonRequired] string Tunnel)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = TunnelMessageTypes.TunnelReady;
}
