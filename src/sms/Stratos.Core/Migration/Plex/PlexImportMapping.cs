// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Migration.Plex;

/// <summary>What only the admin knows: where Plex's folders are in Stratos, and which Plex account is which profile.</summary>
/// <param name="Roots">Plex folder prefix to the location of a Stratos library root.</param>
/// <param name="Accounts">Plex account ID to Stratos profile ID.</param>
public sealed record PlexImportMapping(IReadOnlyList<PlexRootMapping> Roots, IReadOnlyDictionary<long, Guid> Accounts)
{
    /// <summary>Gets a mapping with nothing mapped.</summary>
    public static PlexImportMapping None { get; } = new([], new Dictionary<long, Guid>());
}

/// <summary>One folder of Plex and where the same folder is for Stratos.</summary>
/// <param name="Plex">The folder as Plex sees it.</param>
/// <param name="Stratos">The location of the Stratos library root that holds the same files.</param>
public sealed record PlexRootMapping(string Plex, string Stratos);
