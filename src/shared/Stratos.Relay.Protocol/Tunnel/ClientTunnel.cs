// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol.Tunnel;

/// <summary>
/// A device's answer to the hello on a data connection (<see cref="TunnelMessageTypes.ClientTunnel"/>): it asks for a tunnel
/// to one server and proves it holds its key. The fields and checks are those of <see cref="ClientConnect"/>; the signature
/// is over the <see cref="RelayTunnelTranscript"/>.
/// </summary>
/// <param name="ServerId">The server the device asks for, a UUID in its lowercase 36-character form.</param>
/// <param name="PublicKey">The device's Ed25519 public key, 32 bytes, unpadded base64url.</param>
/// <param name="TimestampMs">When the device signed, in milliseconds since the Unix epoch (UTC).</param>
/// <param name="Signature">The Ed25519 signature over the <see cref="RelayTunnelTranscript"/>, 64 bytes, unpadded base64url.</param>
public sealed record ClientTunnel(
    [property: JsonPropertyName("serverId"), JsonRequired] string ServerId,
    [property: JsonPropertyName("publicKey"), JsonRequired] string PublicKey,
    [property: JsonPropertyName("timestampMs"), JsonRequired] long TimestampMs,
    [property: JsonPropertyName("signature"), JsonRequired] string Signature)
{
    /// <summary>Gets the proof of work for the hello's <see cref="RelayHello.PowBits"/>, written as <c>pow</c>; left out when none was asked for.</summary>
    [JsonPropertyName("pow")]
    public string? Pow { get; init; }

    /// <summary>Gets the access proof for a private relay, written as <c>access</c>; left out without a secret.</summary>
    [JsonPropertyName("access")]
    public string? Access { get; init; }

    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = TunnelMessageTypes.ClientTunnel;
}
