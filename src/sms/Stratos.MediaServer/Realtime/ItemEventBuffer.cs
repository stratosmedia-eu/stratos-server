// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using Stratos.Core.Events;

namespace Stratos.MediaServer.Realtime;

/// <summary>What happened to an item since the last flush.</summary>
public enum ItemChange
{
    /// <summary>The item is new.</summary>
    Added,

    /// <summary>The item changed.</summary>
    Updated,

    /// <summary>The item is gone.</summary>
    Removed,
}

/// <summary>One item's pending change, with the library it belongs to.</summary>
/// <param name="ItemId">The item.</param>
/// <param name="LibraryId">The library the item is in.</param>
/// <param name="Change">What happened to it.</param>
internal readonly record struct PendingItemChange(Guid ItemId, Guid LibraryId, ItemChange Change);

/// <summary>
/// Collects the item events of a scan so that <see cref="ItemEventFlushService"/> sends them in batches (GAPS #55). One
/// entry per item: a scan that adds a film and then updates its metadata sends one <c>ItemAdded</c> with the final summary.
/// </summary>
internal sealed class ItemEventBuffer
{
    private readonly ConcurrentDictionary<Guid, PendingItemChange> _pending = new();

    /// <summary>Records a change, merged with the one already waiting for the same item.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="libraryId">The library the item is in.</param>
    /// <param name="change">What happened.</param>
    public void Record(Guid itemId, Guid libraryId, ItemChange change) =>
        _pending.AddOrUpdate(
            itemId,
            new PendingItemChange(itemId, libraryId, change),
            (_, current) => new PendingItemChange(itemId, libraryId, Merge(current.Change, change)));

    /// <summary>Takes everything that is waiting.</summary>
    /// <returns>The pending changes, one per item.</returns>
    public IReadOnlyList<PendingItemChange> Drain()
    {
        var taken = new List<PendingItemChange>();
        foreach (var itemId in _pending.Keys)
        {
            if (_pending.TryRemove(itemId, out var change))
            {
                taken.Add(change);
            }
        }

        return taken;
    }

    // Added then updated is still added; anything then removed is removed; removed then added again is an update of what
    // the client may still hold.
    private static ItemChange Merge(ItemChange current, ItemChange next) => (current, next) switch
    {
        (ItemChange.Added, ItemChange.Updated) => ItemChange.Added,
        (ItemChange.Removed, ItemChange.Added) => ItemChange.Updated,
        _ => next,
    };
}

/// <summary>Records <see cref="ItemAdded"/> in the <see cref="ItemEventBuffer"/>.</summary>
/// <param name="buffer">The buffer to record in.</param>
internal sealed class ItemAddedSubscriber(ItemEventBuffer buffer) : IEventSubscriber<ItemAdded>
{
    /// <inheritdoc/>
    public Task HandleAsync(ItemAdded domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        buffer.Record(domainEvent.ItemId, domainEvent.LibraryId, ItemChange.Added);
        return Task.CompletedTask;
    }
}

/// <summary>Records <see cref="ItemUpdated"/> in the <see cref="ItemEventBuffer"/>.</summary>
/// <param name="buffer">The buffer to record in.</param>
internal sealed class ItemUpdatedSubscriber(ItemEventBuffer buffer) : IEventSubscriber<ItemUpdated>
{
    /// <inheritdoc/>
    public Task HandleAsync(ItemUpdated domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        buffer.Record(domainEvent.ItemId, domainEvent.LibraryId, ItemChange.Updated);
        return Task.CompletedTask;
    }
}

/// <summary>Records <see cref="ItemRemoved"/> in the <see cref="ItemEventBuffer"/>.</summary>
/// <param name="buffer">The buffer to record in.</param>
internal sealed class ItemRemovedSubscriber(ItemEventBuffer buffer) : IEventSubscriber<ItemRemoved>
{
    /// <inheritdoc/>
    public Task HandleAsync(ItemRemoved domainEvent, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(domainEvent);
        buffer.Record(domainEvent.ItemId, domainEvent.LibraryId, ItemChange.Removed);
        return Task.CompletedTask;
    }
}
