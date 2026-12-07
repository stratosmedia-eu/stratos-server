// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;

namespace Stratos.Relay.Protocol;

/// <summary>Why a peer refuses a message (<see cref="RelayMessageTypes.Error"/>). The sender closes the connection after it.</summary>
/// <param name="Code">One of the <see cref="RelayErrorCodes"/>.</param>
/// <param name="Message">A short English sentence for logs. It never repeats the refused message.</param>
public sealed record RelayErrorMessage(
    [property: JsonPropertyName("code"), JsonRequired] string Code,
    [property: JsonPropertyName("message")] string? Message = null)
{
    /// <summary>Gets the protocol version, written as <c>v</c>.</summary>
    [JsonPropertyName("v")]
    [JsonPropertyOrder(-2)]
    public int Version { get; init; } = RelayProtocol.Version;

    /// <summary>Gets the message type, written as <c>type</c>.</summary>
    [JsonPropertyName("type")]
    [JsonPropertyOrder(-1)]
    public string Type { get; init; } = RelayMessageTypes.Error;

    /// <summary>Creates the message for a refusal.</summary>
    /// <param name="error">The refusal.</param>
    /// <returns>The error message to send.</returns>
    public static RelayErrorMessage From(RelayError error)
    {
        ArgumentNullException.ThrowIfNull(error);
        return new(error.Code, error.Message);
    }
}
