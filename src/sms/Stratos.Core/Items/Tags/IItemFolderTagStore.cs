// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Tags;

/// <summary>
/// Keeps the folder tags of items (ORG-02): the names of the grouping folders an item lies below. The scan writes them
/// again on every scan, so a file moved to another grouping folder changes its tags and nothing else.
/// </summary>
public interface IItemFolderTagStore
{
    /// <summary>Lists the tags of the items of a root.</summary>
    /// <param name="rootId">The root.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>For each item of the root that has tags, the keys of its tags (<see cref="FolderTag.Key"/>), in no particular order.</returns>
    Task<IReadOnlyDictionary<Guid, IReadOnlyList<string>>> ListKeysByRootAsync(Guid rootId, CancellationToken cancellationToken = default);

    /// <summary>Replaces the tags of an item.</summary>
    /// <param name="itemId">The item; it must exist.</param>
    /// <param name="tags">The tags the item has now; empty removes them all.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the rows are stored.</returns>
    Task ReplaceAsync(Guid itemId, IReadOnlyList<FolderTag> tags, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gives every item that has children (a series, a season, an album) the union of the tags of what lies below it, and
    /// takes back tags that no child carries any more.
    /// </summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the rows are stored.</returns>
    Task RebuildContainersAsync(Guid libraryId, CancellationToken cancellationToken = default);
}
