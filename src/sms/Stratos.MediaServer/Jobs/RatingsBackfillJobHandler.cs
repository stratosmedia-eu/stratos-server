// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Queries;
using Stratos.Core.Scanning;
using Stratos.MediaServer.Scanning;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Jobs;

/// <summary>Queues metadata refreshes for items without a usable rating (PROF-05.3).</summary>
/// <param name="items">Lists unrated items.</param>
/// <param name="scanStore">Queues their metadata stages.</param>
/// <param name="refreshRequests">Asks metadata stages to refresh even when their data is current.</param>
/// <param name="scans">Starts the affected library scans.</param>
internal sealed class RatingsBackfillJobHandler(
    IUnratedItemQueries items,
    IScanStore scanStore,
    MetadataRefreshRequests refreshRequests,
    ILibraryScanStarter scans) : IBackgroundJobHandler
{
    /// <summary>The background job kind.</summary>
    public const string JobKind = "ratings.backfill";

    private const int PageSize = PageRequest.MaxPageSize;

    /// <inheritdoc/>
    public string Kind => JobKind;

    /// <inheritdoc/>
    public async Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        var page = await items.ListAsync(new PageRequest(PageRequest.FirstPage, PageSize), cancellationToken).ConfigureAwait(false);
        var unrated = new List<UnratedItem>(page.TotalItems);
        unrated.AddRange(page.Items);
        for (var pageNumber = 2; pageNumber <= page.TotalPages; pageNumber++)
        {
            var next = await items.ListAsync(new PageRequest(pageNumber, PageSize), cancellationToken).ConfigureAwait(false);
            unrated.AddRange(next.Items);
            context.Progress.Report((pageNumber - 1) / (double)page.TotalPages * 0.5);
        }

        if (unrated.Count == 0)
        {
            context.Progress.Report(1);
            return BackgroundJobResult.Success;
        }

        var queued = 0;
        foreach (var library in unrated.GroupBy(item => item.LibraryId))
        {
            var ids = library.Select(item => item.Id).ToArray();
            refreshRequests.Request(ids);
            var rowsQueued = await scanStore.QueueMetadataManyAsync(ids, cancellationToken).ConfigureAwait(false);
            if (rowsQueued > 0)
            {
                _ = scans.TryStart(new Stratos.Core.Scanning.ScanRequest(library.Key));
            }

            queued += rowsQueued;
            context.Progress.Report(0.5 + queued / (double)unrated.Count * 0.5);
        }

        return BackgroundJobResult.Success;
    }
}
