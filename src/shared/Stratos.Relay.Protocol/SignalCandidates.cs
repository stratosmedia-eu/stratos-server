// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// More candidates found later, either way through the relay (<see cref="RelayMessageTypes.SignalCandidates"/>): the
/// client after its offer, the server after its answer, at most <see cref="RelayProtocol.MaxCandidateMessagesPerSide"/>
/// times each per session.
/// </summary>
/// <param name="Session">The session ID (<see cref="RelaySessionIds"/>).</param>
/// <param name="Candidates">One to <see cref="RelayProtocol.MaxCandidatesPerMessage"/> candidates.</param>
public sealed record SignalCandidates(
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
    public string Type { get; init; } = RelayMessageTypes.SignalCandidates;
}
