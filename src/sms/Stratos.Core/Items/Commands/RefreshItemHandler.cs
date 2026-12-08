// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Sdk;

namespace Stratos.Core.Items.Commands;

/// <summary>
/// Queues a fresh metadata and image lookup for one item, for a server admin (GAPS #101). For a series or season the
/// seasons and episodes are queued too. The stages run in the next scan of the item's library, which the caller starts.
/// </summary>
/// <param name="items">Loads the item and its children.</param>
/// <param name="scan">Queues the items at the metadata stage.</param>
/// <param name="requests">Marks the items so that the stages look them up although they have fresh data.</param>
public sealed class RefreshItemHandler(IMediaItemRepository items, IScanStore scan, MetadataRefreshRequests requests)
{
    /// <summary>Queues the refresh.</summary>
    /// <param name="itemId">The item to refresh.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The library to scan, or <see cref="MediaItemErrors.NotFound"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Guid>> HandleAsync(Guid itemId, CancellationToken cancellationToken = default)
    {
        if (await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not { } item
            || item.Kind == ItemKind.MoviePart)
        {
            return MediaItemErrors.NotFound(itemId);
        }

        var all = new List<Guid>();
        var pending = new Queue<Guid>([item.Id]);
        while (pending.TryDequeue(out var id))
        {
            all.Add(id);
            foreach (var child in await items.GetChildrenAsync(id, cancellationToken).ConfigureAwait(false))
            {
                if (child.Kind != ItemKind.MoviePart)
                {
                    pending.Enqueue(child.Id);
                }
            }
        }

        requests.Request(all);
        await scan.QueueMetadataManyAsync(all, cancellationToken).ConfigureAwait(false);

        return item.LibraryId;
    }
}
