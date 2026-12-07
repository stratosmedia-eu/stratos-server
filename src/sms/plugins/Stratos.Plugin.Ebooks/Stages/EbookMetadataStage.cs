// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Ebooks.Data;
using Stratos.Plugin.Ebooks.Model;
using Stratos.Plugin.Ebooks.Reading;
using Stratos.Plugin.Ebooks.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Ebooks.Stages;

/// <summary>
/// Reads what a book's file says about itself (EPUB package, PDF XMP) and stores it: title, year, authors, series, and the
/// rest in the plugin's tables. A file that cannot be read as a book is stored with its format only and never stops the
/// scan; an unreachable file is retried.
/// </summary>
/// <param name="items">The server's items.</param>
/// <param name="store">The ebook tables.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="storageProviders">Reads files of every kind of root.</param>
/// <param name="events">Tells the rest of the server about a changed item.</param>
/// <param name="ids">Makes IDs for new authors and series.</param>
/// <param name="time">The clock.</param>
internal sealed class EbookMetadataStage(
    IMediaItemRepository items,
    IEbookStore store,
    IStorageRootResolver rootResolver,
    IEnumerable<IStorageProvider> storageProviders,
    IEventPublisher events,
    IIdGenerator ids,
    TimeProvider time) : IScanStage
{
    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingMetadata;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Ebook || item.Kind != ItemKind.Book || item.RootId is not { } rootId || item.Path is not { } path
            || EbookFileTypes.GetFormat(path) is not { } format)
        {
            return Result.Success();
        }

        var read = await EbookFiles.ReadAsync(
            rootResolver,
            storageProviders,
            library,
            rootId,
            path,
            file => format == BookFormat.Epub ? EpubReader.ReadMetadata(file) : PdfReader.ReadMetadata(file),
            cancellationToken).ConfigureAwait(false);
        if (read.IsFailure && read.Error != EbookErrors.Malformed)
        {
            // A file that is gone is the scan's business (it marks it missing); anything else is retried.
            return read.Error == StorageErrors.NotFound ? Result.Success() : read.Error;
        }

        var metadata = read.IsSuccess ? read.Value : BookMetadata.Empty;
        var now = time.GetUtcNow();
        var authorIds = new List<Guid>();
        foreach (var (name, sortName) in metadata.Authors)
        {
            authorIds.Add((await store.EnsureAuthorAsync(NamedEntry.FromName(ids.NewId(), library.Id, name, now, sortName), cancellationToken).ConfigureAwait(false)).Id);
        }

        var series = new List<BookSeriesEntry>();
        if (metadata.Series is { } entry)
        {
            var stored = await store.EnsureSeriesAsync(NamedEntry.FromName(ids.NewId(), library.Id, entry.Name, now), cancellationToken).ConfigureAwait(false);
            series.Add(new BookSeriesEntry(stored.Id, entry.Position));
        }

        var previous = await store.GetBookAsync(item.Id, cancellationToken).ConfigureAwait(false);
        await store.SaveBookAsync(new EbookDetails(item.Id, library.Id, format)
        {
            Publisher = metadata.Publisher,
            PublishedDate = metadata.PublishedDate,
            Language = metadata.Language,
            Isbn = metadata.Isbn,
            Description = metadata.Description,
            PageCount = metadata.PageCount,
            AuthorIds = authorIds,
            Series = series,
        }, cancellationToken).ConfigureAwait(false);
        if (previous is not null && (!previous.AuthorIds.SequenceEqual(authorIds) || !previous.Series.SequenceEqual(series)))
        {
            await store.DeleteUnusedAsync(library.Id, cancellationToken).ConfigureAwait(false);
        }

        return await RetitleAsync(item, metadata, now, cancellationToken).ConfigureAwait(false);
    }

    // The file's own title wins over the file name; the year comes with it.
    private async Task<Result> RetitleAsync(MediaItem item, BookMetadata metadata, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var title = metadata.Title ?? item.Title;
        var year = metadata.Year ?? item.Year;
        if (title == item.Title && year == item.Year && (metadata.SortTitle is null || metadata.SortTitle == item.SortTitle))
        {
            return Result.Success();
        }

        var changed = MediaItem.Create(
            item.Id,
            item.LibraryId,
            item.Kind,
            title,
            item.DateAdded,
            item.ParentId,
            metadata.SortTitle,
            year,
            item.RootId,
            item.Path,
            item.DurationMs,
            item.ExternalIds,
            item.Ratings,
            now,
            item.IndexNumber,
            item.IndexNumberEnd);
        var updated = changed.IsSuccess ? await items.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false) : Result.Failure(changed.Error);
        if (updated.IsSuccess)
        {
            await events.PublishAsync(new ItemUpdated(item.Id, item.LibraryId, item.Kind, now), cancellationToken).ConfigureAwait(false);
        }

        return updated;
    }
}
