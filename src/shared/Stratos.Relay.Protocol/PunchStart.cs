// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// Relay to both peers, once per session right after it passed on the answer (<see cref="RelayMessageTypes.PunchStart"/>):
/// both start sending to the other's candidates <paramref name="DelayMs"/> after they receive it. A delay, not a clock
/// time, so the peers' clocks do not matter.
/// </summary>
/// <param name="Session">The session ID (<see cref="RelaySessionIds"/>).</param>
/// <param name="DelayMs">Milliseconds to wait before punching, 0 to <see cref="RelayProtocol.MaxPunchDelayMs"/>.</param>
public sealed record PunchStart(
    [property: JsonPropertyName("session"), JsonRequired] string Session,
    [property: JsonPropertyName("delayMs"), JsonRequired] int DelayMs)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.PunchStart;
}
