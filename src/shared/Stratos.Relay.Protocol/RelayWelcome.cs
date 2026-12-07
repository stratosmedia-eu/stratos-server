// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The relay accepted the registration (<see cref="RelayMessageTypes.RelayWelcome"/>) and announces the capabilities it
/// offers this server (D-32). The server uses only those its owner allowed (<see cref="RelayCapabilities.Select"/>).
/// </summary>
/// <param name="Capabilities">The capability names (<see cref="RelayCapabilities"/>), at most <see cref="RelayProtocol.MaxCapabilities"/>.</param>
public sealed record RelayWelcome(
    [property: JsonPropertyName("capabilities"), JsonRequired] IReadOnlyList<string> Capabilities)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.RelayWelcome;
}
