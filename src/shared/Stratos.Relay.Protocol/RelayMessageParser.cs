// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;
using System.Text.Json;

namespace Stratos.Relay.Protocol;

/// <summary>Checks one received message against the protocol before anything else looks at it.</summary>
public static class RelayMessageParser
{
    /// <summary>
    /// Reads the envelope of a message. The size is checked first, then the JSON, then the version and the type.
    /// </summary>
    /// <param name="message">The UTF-8 bytes of one message.</param>
    /// <param name="envelope">The envelope when the message is acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when the message is refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the message is acceptable.</returns>
    public static bool TryParse(
        ReadOnlySpan<byte> message,
        [NotNullWhen(true)] out RelayEnvelope? envelope,
        [NotNullWhen(false)] out RelayError? error)
    {
        envelope = null;
        if (message.Length > RelayProtocol.MaxMessageBytes)
        {
            error = new(RelayErrorCodes.TooLarge, "The message is larger than the protocol allows.");
            return false;
        }

        RelayEnvelope? parsed;
        try
        {
            parsed = JsonSerializer.Deserialize(message, RelayJsonContext.Default.RelayEnvelope);
        }
        catch (JsonException)
        {
            parsed = null;
        }

        if (parsed is null || parsed.Type is null || !IsValidType(parsed.Type))
        {
            error = new(RelayErrorCodes.Malformed, "The message is not a valid relay message.");
            return false;
        }

        if (parsed.Version != RelayProtocol.Version)
        {
            error = new(RelayErrorCodes.UnsupportedVersion, "The protocol version is not supported.");
            return false;
        }

        envelope = parsed;
        error = null;
        return true;
    }

    private static bool IsValidType(string type) =>
        type.Length is > 0 and <= RelayProtocol.MaxTypeLength
        && type.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '.' or '_' or '-');
}
