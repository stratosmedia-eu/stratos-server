// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// Client to server through the relay, once per session and first (<see cref="RelayMessageTypes.SignalOffer"/>): the
/// client's candidates for hole punching.
/// </summary>
/// <param name="Session">The session ID (<see cref="RelaySessionIds"/>).</param>
/// <param name="Candidates">The client's candidates, at most <see cref="RelayProtocol.MaxCandidatesPerMessage"/>.</param>
public sealed record SignalOffer(
    [property: JsonPropertyName("session"), JsonRequired] string Session,
    [property: JsonPropertyName("candidates"), JsonRequired] IReadOnlyList<RelayCandidate> Candidates)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.SignalOffer;
}
