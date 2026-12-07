// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Relay.Protocol;

/// <summary>The one text form of a server ID on the protocol: a UUID in lowercase, 36 characters, never all zeros (section 3.2).</summary>
public static class RelayServerIds
{
    /// <summary>Reads a server ID in its exact form.</summary>
    /// <param name="text">The text.</param>
    /// <param name="serverId">The server ID; otherwise <see cref="Guid.Empty"/>.</param>
    /// <returns><c>true</c> when the text is a server ID in its one form.</returns>
    public static bool TryParse(string? text, out Guid serverId) =>
        Guid.TryParseExact(text, "D", out serverId)
        && serverId != Guid.Empty
        && string.Equals(serverId.ToString("D"), text, StringComparison.Ordinal);
}
