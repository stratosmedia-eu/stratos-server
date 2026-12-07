// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using System.Text;
using Stratos.Core.Items.Queries;

namespace Stratos.Plugin.JellyfinCompat.Browsing;

/// <summary>
/// Genre identifiers for Jellyfin clients (CAPI-12). Stratos stores a genre as a name, a Jellyfin client wants an id it can send
/// back as <c>GenreIds</c>; the id is derived from the name (any case), so it is the same on every request and every server.
/// </summary>
internal static class CompatGenres
{
    /// <summary>Gets the identifier of a genre.</summary>
    /// <param name="name">The genre name; case and surrounding spaces do not matter.</param>
    /// <returns>The identifier, the first 16 bytes of a SHA-256 of the lower-case name.</returns>
    public static Guid IdOf(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return new Guid(SHA256.HashData(Encoding.UTF8.GetBytes("stratos-genre:" + name.Trim().ToLowerInvariant()))[..16]);
    }

    /// <summary>Finds the genre names behind identifiers a client sent.</summary>
    /// <param name="ids">The identifiers.</param>
    /// <param name="known">The genres of the server the identifiers may belong to.</param>
    /// <returns>The names of the known genres whose identifier is in <paramref name="ids"/>.</returns>
    public static IReadOnlyList<string> NamesOf(IReadOnlyCollection<Guid> ids, IEnumerable<GenreCount> known)
    {
        ArgumentNullException.ThrowIfNull(ids);
        ArgumentNullException.ThrowIfNull(known);
        return [.. known.Where(genre => ids.Contains(IdOf(genre.Name))).Select(genre => genre.Name)];
    }
}
