// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The server's answer to a <see cref="RelayHello"/> (<see cref="RelayMessageTypes.ServerRegister"/>). It does not repeat
/// the relay ID or the nonce: the relay checks the signature against its own, so an answer made for another relay or
/// another connection cannot verify.
/// </summary>
/// <param name="ServerId">The server's ID, a UUID in its lowercase 36-character form.</param>
/// <param name="PublicKey">The server's Ed25519 public key, 32 bytes, unpadded base64url.</param>
/// <param name="TimestampMs">When the server signed, in milliseconds since the Unix epoch (UTC).</param>
/// <param name="Signature">The Ed25519 signature over the <see cref="RelayRegistrationTranscript"/>, 64 bytes, unpadded base64url.</param>
public sealed record ServerRegister(
    [property: JsonPropertyName("serverId"), JsonRequired] string ServerId,
    [property: JsonPropertyName("publicKey"), JsonRequired] string PublicKey,
    [property: JsonPropertyName("timestampMs"), JsonRequired] long TimestampMs,
    [property: JsonPropertyName("signature"), JsonRequired] string Signature)
{
    /// <summary>
    /// Gets the proof of work for the hello's <see cref="RelayHello.PowBits"/>, <see cref="RelayProtocol.PowNonceBytes"/>
    /// bytes, unpadded base64url, written as <c>pow</c>; left out when the hello asked for none (SMRS-04).
    /// </summary>
    [JsonPropertyName("pow")]
    public string? Pow { get; init; }

    /// <summary>
    /// Gets the server's certificate from the registration authority (SMRS-03, section 13), 236 characters; a relay that trusts
    /// an authority requires it, any other relay ignores it.
    /// </summary>
    [JsonPropertyName("certificate")]
    public string? Certificate { get; init; }

    /// <summary>
    /// Gets the access proof for a private relay (<see cref="RelayAccessSecret"/>), <see cref="RelayProtocol.AccessProofBytes"/>
    /// bytes, unpadded base64url, written as <c>access</c>; left out by a peer that has no secret for this relay (SMRS-04).
    /// </summary>
    [JsonPropertyName("access")]
    public string? Access { get; init; }

    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.ServerRegister;
}
