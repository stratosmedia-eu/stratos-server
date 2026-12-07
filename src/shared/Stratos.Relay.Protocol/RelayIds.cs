// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>
/// The relay ID: the relay's public host name in lowercase ASCII (for example <c>eu-fra-1.relay.stratosmedia.eu</c>),
/// the name a server connects to and TLS checks. It goes into the signed registration transcript, so a signature
/// made for one relay never verifies on another.
/// </summary>
public static class RelayIds
{
    /// <summary>The longest relay ID in characters (the DNS limit).</summary>
    public const int MaxLength = 253;

    /// <summary>Checks that a text is a relay ID: DNS labels of <c>a-z 0-9 -</c>, 1 to 63 characters, no hyphen at either end.</summary>
    /// <param name="relayId">The text to check.</param>
    /// <returns><c>true</c> when it is a valid relay ID.</returns>
    public static bool IsValid(string? relayId)
    {
        if (string.IsNullOrEmpty(relayId) || relayId.Length > MaxLength)
        {
            return false;
        }

        foreach (var label in relayId.Split('.'))
        {
            if (label.Length is 0 or > 63 || label[0] == '-' || label[^1] == '-'
                || !label.All(character => character is (>= 'a' and <= 'z') or (>= '0' and <= '9') or '-'))
            {
                return false;
            }
        }

        return true;
    }
}
