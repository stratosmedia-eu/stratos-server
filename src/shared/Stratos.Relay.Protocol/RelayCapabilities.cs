// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Diagnostics.CodeAnalysis;

namespace Stratos.Relay.Protocol;

/// <summary>
/// The capabilities a relay may announce in its <see cref="RelayWelcome"/> (D-32). A name never changes its meaning; a new
/// capability comes with a new protocol version, so an unknown name is an error, never something to skip.
/// </summary>
public static class RelayCapabilities
{
    /// <summary>Connection help: rendezvous, STUN and hole-punch signaling. Never media.</summary>
    public const string ConnectionHelp = "connection-help";

    /// <summary>Media relay: end-to-end encrypted streams pass through the relay. Never on an official relay (D-32).</summary>
    public const string MediaRelay = "media-relay";

    /// <summary>Gets every capability this protocol version defines.</summary>
    public static IReadOnlySet<string> Known { get; } = new HashSet<string>(StringComparer.Ordinal) { ConnectionHelp, MediaRelay };

    /// <summary>Gets the official set, and the default a server allows for every relay: connection help only (D-32).</summary>
    public static IReadOnlySet<string> Official { get; } = new HashSet<string>(StringComparer.Ordinal) { ConnectionHelp };

    /// <summary>Checks an announced list: at most <see cref="RelayProtocol.MaxCapabilities"/> names, each known, none twice.</summary>
    /// <param name="announced">The names in the welcome.</param>
    /// <param name="capabilities">The names as a set when the list is acceptable; otherwise <c>null</c>.</param>
    /// <param name="error">The reason when the list is refused; otherwise <c>null</c>.</param>
    /// <returns><c>true</c> when the list is acceptable.</returns>
    public static bool TryRead(
        IReadOnlyList<string> announced,
        [NotNullWhen(true)] out IReadOnlySet<string>? capabilities,
        [NotNullWhen(false)] out RelayError? error)
    {
        ArgumentNullException.ThrowIfNull(announced);
        capabilities = null;
        if (announced.Count > RelayProtocol.MaxCapabilities)
        {
            error = new(RelayErrorCodes.LimitExceeded, "The relay announces more capabilities than the protocol allows.");
            return false;
        }

        var set = new HashSet<string>(StringComparer.Ordinal);
        foreach (var name in announced)
        {
            if (name is null || !Known.Contains(name))
            {
                error = new(RelayErrorCodes.UnknownCapability, "The relay announces a capability this protocol version does not define.");
                return false;
            }

            if (!set.Add(name))
            {
                error = new(RelayErrorCodes.Malformed, "The relay announces a capability twice.");
                return false;
            }
        }

        capabilities = set;
        error = null;
        return true;
    }

    /// <summary>
    /// The capabilities a server uses on a relay: those the relay announced and the server's owner allowed. A relay
    /// cannot add one the owner did not switch on; the default allowance is <see cref="Official"/>.
    /// </summary>
    /// <param name="announced">The relay's announcement, checked by <see cref="TryRead"/>.</param>
    /// <param name="allowed">What the owner allows on this relay.</param>
    /// <returns>The intersection.</returns>
    public static IReadOnlySet<string> Select(IReadOnlySet<string> announced, IReadOnlySet<string> allowed)
    {
        ArgumentNullException.ThrowIfNull(announced);
        ArgumentNullException.ThrowIfNull(allowed);
        return announced.Where(name => allowed.Contains(name) && Known.Contains(name)).ToHashSet(StringComparer.Ordinal);
    }
}
