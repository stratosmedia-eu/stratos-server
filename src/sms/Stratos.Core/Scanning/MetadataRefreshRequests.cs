// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;

namespace Stratos.Core.Scanning;

/// <summary>
/// The items an admin asked to refresh (GAPS #101): the metadata and image stages ask it whether to look up an item again
/// although it has fresh texts or images. Kept in memory, because a refresh runs at once; a restart forgets what has not run.
/// </summary>
public sealed class MetadataRefreshRequests
{
    private readonly ConcurrentDictionary<Guid, byte> _items = new();

    /// <summary>Marks items as to be refreshed.</summary>
    /// <param name="itemIds">The items.</param>
    public void Request(IEnumerable<Guid> itemIds)
    {
        ArgumentNullException.ThrowIfNull(itemIds);
        foreach (var id in itemIds)
        {
            _items[id] = 0;
        }
    }

    /// <summary>Gets whether an item is marked.</summary>
    /// <param name="itemId">The item.</param>
    /// <returns><c>true</c> when the item is to be refreshed.</returns>
    public bool IsRequested(Guid itemId) => _items.ContainsKey(itemId);

    /// <summary>Removes the mark of an item that was refreshed.</summary>
    /// <param name="itemId">The item.</param>
    public void Complete(Guid itemId) => _items.TryRemove(itemId, out _);
}
