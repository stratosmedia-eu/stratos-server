// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// Changes to the list of client public keys allowed to ask the relay for this server
/// (<see cref="RelayMessageTypes.ServerClients"/>). The list starts empty on every connection; the relay learns public
/// keys only, never a token or a secret. Removals apply before additions.
/// </summary>
/// <param name="Add">Ed25519 public keys to allow, 32 bytes each, unpadded base64url.</param>
/// <param name="Remove">Ed25519 public keys to stop allowing.</param>
public sealed record ServerClients(
    [property: JsonPropertyName("add")] IReadOnlyList<string>? Add = null,
    [property: JsonPropertyName("remove")] IReadOnlyList<string>? Remove = null)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.ServerClients;
}
