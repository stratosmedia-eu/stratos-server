// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>Relay to a data connection, the last message (<see cref="TunnelMessageTypes.TunnelClose"/>): why the tunnel ended.</summary>
/// <param name="Tunnel">The tunnel ID.</param>
/// <param name="Reason">One of the <see cref="TunnelCloseReasons"/>.</param>
public sealed record TunnelClose(
    [property: JsonPropertyName("tunnel"), JsonRequired] string Tunnel,
    [property: JsonPropertyName("reason"), JsonRequired] string Reason)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = TunnelMessageTypes.TunnelClose;
}
