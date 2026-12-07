// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>
/// Server to relay, the answer to the hello on the server's data connection (<see cref="TunnelMessageTypes.ServerJoin"/>):
/// it joins a tunnel with the secret of its <see cref="TunnelOpen"/>. No signature and no proof of work: the 256-bit secret,
/// handed out seconds earlier on the server's authenticated signaling connection, is the proof.
/// </summary>
/// <param name="Tunnel">The tunnel ID.</param>
/// <param name="Join">The join secret, 32 bytes, unpadded base64url.</param>
public sealed record ServerJoin(
    [property: JsonPropertyName("tunnel"), JsonRequired] string Tunnel,
    [property: JsonPropertyName("join"), JsonRequired] string Join)
{
    /// <summary>Gets the access proof for a private relay, written as <c>access</c>; left out without a secret.</summary>
    [JsonPropertyName("access")]
    public string? Access { get; init; }

    /// <summary>Gets the type name only, so the join secret never reaches a log through <c>ToString</c>.</summary>
    /// <returns>The type name.</returns>
    public override string ToString() => nameof(ServerJoin);

    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = TunnelMessageTypes.ServerJoin;
}
