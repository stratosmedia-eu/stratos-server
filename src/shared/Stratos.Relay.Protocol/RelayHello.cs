// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>The relay's first message on a connection (<see cref="RelayMessageTypes.RelayHello"/>).</summary>
/// <param name="RelayId">The relay's ID (<see cref="RelayIds"/>): its public host name. A server answers only a hello that names the relay it connected to.</param>
/// <param name="Nonce">
/// <see cref="RelayProtocol.NonceBytes"/> fresh random bytes, unpadded base64url. Valid once, on this connection only,
/// for at most <see cref="RelayProtocol.MaxChallengeLifetimeMs"/>.
/// </param>
public sealed record RelayHello(
    [property: JsonPropertyName("relayId"), JsonRequired] string RelayId,
    [property: JsonPropertyName("nonce"), JsonRequired] string Nonce)
{
    /// <summary>
    /// Gets the proof-of-work difficulty in leading zero bits, written as <c>powBits</c> and left out when 0 (SMRS-04). The
    /// answer must carry a <see cref="RelayProofOfWork"/> that meets it. At most <see cref="RelayProtocol.MaxPowBits"/>.
    /// </summary>
    [JsonPropertyName("powBits")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
    public int PowBits { get; init; }

    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.RelayHello;
}
