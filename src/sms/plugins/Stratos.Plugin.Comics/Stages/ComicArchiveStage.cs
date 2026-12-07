// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Events;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Comics.Data;
using Stratos.Plugin.Comics.Model;
using Stratos.Plugin.Comics.Reading;
using Stratos.Plugin.Comics.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Comics.Stages;

/// <summary>
/// Reads a comic's archive through its root's storage provider (so SMB works): the pages in natural order and
/// ComicInfo.xml, and stores them; the item takes ComicInfo's title, number, and year. A file that cannot be read as a
/// comic is stored with its format and no pages and never stops the scan; an unreachable file is retried.
/// </summary>
/// <param name="items">The server's items.</param>
/// <param name="store">The comic tables.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="storageProviders">Reads files of every kind of root.</param>
/// <param name="events">Tells the rest of the server about a changed item.</param>
/// <param name="time">The clock.</param>
internal sealed class ComicArchiveStage(
    IMediaItemRepository items,
    IComicStore store,
    IStorageRootResolver rootResolver,
    IEnumerable<IStorageProvider> storageProviders,
    IEventPublisher events,
    TimeProvider time) : IScanStage
{
    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingMetadata;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Comic || item.Kind != ItemKind.ComicIssue || item.RootId is not { } rootId || item.Path is not { } path
            || ComicFileTypes.GetFormat(path) is not { } format)
        {
            return Result.Success();
        }

        // PDF pages need a renderer (CMX-02 or later): stored with the format only.
        var read = format == ComicFormat.Pdf
            ? ComicErrors.Malformed
            : await ComicFiles.ReadAsync(rootResolver, storageProviders, library, rootId, path, ComicArchive.Read, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure && read.Error != ComicErrors.Malformed && read.Error != ComicErrors.NoPages)
        {
            // A file that is gone is the scan's business (it marks it missing); anything else is retried.
            return read.Error == StorageErrors.NotFound ? Result.Success() : read.Error;
        }

        var (pages, info) = read.IsSuccess ? read.Value : ([], ComicInfo.Empty);
        await store.SaveIssueAsync(new ComicDetails(item.Id, library.Id, format)
        {
            SeriesName = info.Series,
            SeriesGroup = info.SeriesGroup,
            StoryArc = info.StoryArc,
            Number = info.Number,
            Volume = info.Volume,
            Summary = info.Summary,
            Publisher = info.Publisher,
            PublishedDate = info.PublishedDate,
            Language = info.Language,
            IsManga = info.IsManga,
            Direction = info.Direction,
            AgeRating = info.AgeRating,
            Credits = info.Credits,
            Pages = pages,
        }, cancellationToken).ConfigureAwait(false);
        return await RetitleAsync(item, info, cancellationToken).ConfigureAwait(false);
    }

    // ComicInfo's title, number, and year win over what the file name said.
    private async Task<Result> RetitleAsync(MediaItem item, ComicInfo info, CancellationToken cancellationToken)
    {
        var title = info.Title ?? item.Title;
        var year = info.Year ?? item.Year;
        var number = int.TryParse(info.Number, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : item.IndexNumber;
        if (title == item.Title && year == item.Year && number == item.IndexNumber)
        {
            return Result.Success();
        }

        var now = time.GetUtcNow();
        var changed = MediaItem.Create(
            item.Id,
            item.LibraryId,
            item.Kind,
            title,
            item.DateAdded,
            item.ParentId,
            sortTitle: null,
            year,
            item.RootId,
            item.Path,
            item.DurationMs,
            item.ExternalIds,
            item.Ratings,
            now,
            number,
            indexNumberEnd: null);
        var updated = changed.IsSuccess ? await items.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false) : Result.Failure(changed.Error);
        if (updated.IsSuccess)
        {
            await events.PublishAsync(new ItemUpdated(item.Id, item.LibraryId, item.Kind, now), cancellationToken).ConfigureAwait(false);
        }

        return updated;
    }
}
