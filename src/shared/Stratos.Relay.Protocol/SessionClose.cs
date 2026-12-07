// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>
/// Ends a session (<see cref="RelayMessageTypes.SessionClose"/>): either peer may send it, the relay passes it on, and the
/// relay sends it itself when the session's lifetime ends or a peer goes away. A client connection is closed after it.
/// </summary>
/// <param name="Session">The session ID (<see cref="RelaySessionIds"/>).</param>
/// <param name="Reason">One of the <see cref="SessionCloseReasons"/>.</param>
public sealed record SessionClose(
    [property: JsonPropertyName("session"), JsonRequired] string Session,
    [property: JsonPropertyName("reason"), JsonRequired] string Reason)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.SessionClose;
}
