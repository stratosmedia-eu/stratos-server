// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// Relay to server: a client the server allows asks for a session (<see cref="RelayMessageTypes.SessionOpen"/>). The
/// server checks the key against its own list too: the relay is not trusted, and the direct connection that follows
/// authenticates both ends with their own keys.
/// </summary>
/// <param name="Session">The session ID (<see cref="RelaySessionIds"/>).</param>
/// <param name="ClientKey">The client's Ed25519 public key, 32 bytes, unpadded base64url.</param>
public sealed record SessionOpen(
    [property: JsonPropertyName("session"), JsonRequired] string Session,
    [property: JsonPropertyName("clientKey"), JsonRequired] string ClientKey)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.SessionOpen;
}
