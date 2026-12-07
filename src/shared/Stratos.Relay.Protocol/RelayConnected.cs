// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// Relay to client: the server allows the client's key and the relay opened a session
/// (<see cref="RelayMessageTypes.RelayConnected"/>). The client sends its <see cref="SignalOffer"/> next.
/// </summary>
/// <param name="Session">The session ID (<see cref="RelaySessionIds"/>).</param>
public sealed record RelayConnected(
    [property: JsonPropertyName("session"), JsonRequired] string Session)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.RelayConnected;
}
