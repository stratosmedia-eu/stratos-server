// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Ids;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Grouping;
using Stratos.Plugin.Music.Model;
using Stratos.Plugin.Music.Tags;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Music;

namespace Stratos.Plugin.Music.Stages;

/// <summary>
/// The metadata stage of a music library (MUS-02): reads a track's tags through its storage provider (an SMB share
/// too), files it under its album (creating the album when it is new, <see cref="AlbumGrouping"/>), and stores the
/// artists and what only music knows about the album and the track.
/// </summary>
/// <remarks>
/// It runs again whenever the file changes, so a retagged track moves to its new album; an album left without tracks
/// is deleted, and so are artists nothing credits any more.
/// </remarks>
/// <param name="items">Loads and saves items.</param>
/// <param name="store">The music tables.</param>
/// <param name="tags">Reads tags.</param>
/// <param name="rootResolver">Turns a root into a storage root with its logon.</param>
/// <param name="storageProviders">The storage providers, one per kind of root.</param>
/// <param name="events">Publishes added, updated, and removed albums.</param>
/// <param name="ids">Makes IDs for new albums and artists.</param>
/// <param name="time">The clock.</param>
internal sealed class MusicTagsStage(
    IMediaItemRepository items,
    IMusicStore store,
    ITagReader tags,
    IStorageRootResolver rootResolver, IEnumerable<IStorageProvider> storageProviders,
    IEventPublisher events,
    IIdGenerator ids,
    TimeProvider time) : IScanStage
{
    /// <summary>The most genres kept for an album, gathered from its tracks.</summary>
    public const int MaxAlbumGenres = 10;

    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingMetadata;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Music || item.Kind != ItemKind.Track || item.RootId is not { } rootId || item.Path is not { } path)
        {
            return Result.Success();
        }

        var read = await ReadTagsAsync(library, rootId, path, cancellationToken).ConfigureAwait(false);
        if (read.IsFailure)
        {
            return read.Error;
        }

        var tagged = read.Value;
        var album = AlbumGrouping.Decide(rootId, path, tagged);
        var albumId = await EnsureAlbumAsync(library, album, cancellationToken).ConfigureAwait(false);
        if (albumId.IsFailure)
        {
            return albumId.Error;
        }

        var updated = await SaveTrackItemAsync(item, tagged, albumId.Value, album, cancellationToken).ConfigureAwait(false);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        await SaveAlbumDetailsAsync(library, albumId.Value, album, tagged, cancellationToken).ConfigureAwait(false);
        await SaveTrackDetailsAsync(library, item.Id, album.DiscNumber, tagged, cancellationToken).ConfigureAwait(false);

        if (item.ParentId is { } oldAlbumId && oldAlbumId != albumId.Value)
        {
            await RemoveIfEmptyAsync(library, oldAlbumId, cancellationToken).ConfigureAwait(false);
        }

        return Result.Success();
    }

    private async Task<Result<AudioTags>> ReadTagsAsync(Library library, Guid rootId, string path, CancellationToken cancellationToken)
    {
        var root = library.Roots.FirstOrDefault(each => each.Id == rootId);
        var provider = root is null ? null : storageProviders.FirstOrDefault(each => each.Kind == root.Kind);
        if (root is null || provider is null)
        {
            return MusicErrors.RootMissing;
        }

        var opened = await provider.OpenReadAsync(await rootResolver.ResolveAsync(root, cancellationToken).ConfigureAwait(false), path, cancellationToken).ConfigureAwait(false);
        if (opened.IsFailure)
        {
            // A file that is gone is the scan's business (it marks it missing); an unreachable share is retried.
            return opened.Error == StorageErrors.NotFound ? AudioTags.Empty : opened.Error;
        }

        await using (opened.Value.ConfigureAwait(false))
        {
            try
            {
                return await tags.ReadAsync(opened.Value, path, cancellationToken).ConfigureAwait(false);
            }
            catch (IOException)
            {
                return MusicErrors.FileUnreadable;
            }
        }
    }

    private async Task<Result<Guid>> EnsureAlbumAsync(Library library, AlbumIdentity album, CancellationToken cancellationToken)
    {
        if (await store.FindAlbumAsync(library.Id, album.GroupingKey, cancellationToken).ConfigureAwait(false) is { } existingId)
        {
            if (await items.GetByIdAsync(existingId, cancellationToken).ConfigureAwait(false) is { } existing
                && (existing.Title != album.Title || existing.Year != album.Year || !existing.ExternalIds.Equals(AlbumExternalIds(existing.ExternalIds, album))))
            {
                var changed = Rebuild(existing, album.Title, album.Year, existing.ParentId, existing.IndexNumber, AlbumExternalIds(existing.ExternalIds, album));
                if (changed.IsSuccess && (await items.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false)).IsSuccess)
                {
                    await events.PublishAsync(new ItemUpdated(existingId, library.Id, ItemKind.Album, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
                }
            }

            return existingId;
        }

        var created = MediaItem.Create(
            ids.NewId(),
            library.Id,
            ItemKind.Album,
            album.Title,
            time.GetUtcNow(),
            year: album.Year,
            externalIds: AlbumExternalIds(ExternalIds.Empty, album));
        if (created.IsFailure)
        {
            return created.Error;
        }

        var added = await items.AddAsync(created.Value, cancellationToken).ConfigureAwait(false);
        if (added.IsFailure)
        {
            return added.Error;
        }

        // The details hold the grouping key, so the next track of this album finds it.
        await store.SaveAlbumAsync(new AlbumDetails(created.Value.Id, library.Id, album.GroupingKey, album.AlbumArtist), cancellationToken).ConfigureAwait(false);
        await events.PublishAsync(new ItemAdded(created.Value.Id, library.Id, ItemKind.Album, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return created.Value.Id;
    }

    private async Task<Result> SaveTrackItemAsync(MediaItem item, AudioTags tagged, Guid albumId, AlbumIdentity album, CancellationToken cancellationToken)
    {
        var externalIds = new Dictionary<string, string>(item.ExternalIds.Values, StringComparer.Ordinal);
        Set(externalIds, ExternalIdKeys.Recording, tagged.RecordingId);
        var rebuilt = Rebuild(
            item,
            tagged.Title ?? item.Title,
            album.Year,
            albumId,
            tagged.TrackNumber ?? item.IndexNumber,
            ExternalIds.Create(externalIds).IsSuccess ? ExternalIds.Create(externalIds).Value : item.ExternalIds);
        if (rebuilt.IsFailure)
        {
            return rebuilt.Error;
        }

        return await items.UpdateAsync(rebuilt.Value, cancellationToken).ConfigureAwait(false);
    }

    private async Task SaveAlbumDetailsAsync(Library library, Guid albumId, AlbumIdentity album, AudioTags tagged, CancellationToken cancellationToken)
    {
        var artistIds = new List<Guid>();
        foreach (var credit in album.Artists)
        {
            artistIds.Add((await EnsureArtistAsync(library, credit, cancellationToken).ConfigureAwait(false)).Id);
        }

        // Tracks add to what their album already knows: discs and genres gather; the rest is the same on every track.
        var known = await store.GetAlbumAsync(albumId, cancellationToken).ConfigureAwait(false);
        var discs = (known?.Discs ?? []).Where(disc => disc.Number != album.DiscNumber).ToList();
        if (album.DiscSubtitle is { } subtitle)
        {
            discs.Add(new MusicDisc(album.DiscNumber, subtitle));
        }

        await store.SaveAlbumAsync(new AlbumDetails(albumId, library.Id, album.GroupingKey, album.AlbumArtist)
        {
            ArtistIds = artistIds,
            PrimaryType = album.PrimaryType ?? known?.PrimaryType,
            IsCompilation = album.IsCompilation,
            ReleaseDate = album.ReleaseDate ?? known?.ReleaseDate,
            OriginalYear = album.OriginalYear ?? known?.OriginalYear,
            MusicBrainzReleaseId = album.ReleaseId ?? known?.MusicBrainzReleaseId,
            MusicBrainzReleaseGroupId = album.ReleaseGroupId ?? known?.MusicBrainzReleaseGroupId,
            Discs = [.. discs.OrderBy(disc => disc.Number)],
            Genres = [.. (known?.Genres ?? []).Concat(tagged.Genres).DistinctBy(genre => genre.ToLowerInvariant()).Take(MaxAlbumGenres)],
        }, cancellationToken).ConfigureAwait(false);
    }

    private async Task SaveTrackDetailsAsync(Library library, Guid trackId, int discNumber, AudioTags tagged, CancellationToken cancellationToken)
    {
        var roles = new List<(ArtistCredit Credit, ArtistRole Role)>();
        roles.AddRange(AlbumGrouping.Credits(tagged.Artists, tagged.ArtistsSort, tagged.ArtistIds).Select(credit => (credit, ArtistRole.Artist)));
        if (roles.Count == 0 && tagged.Artist is { } single)
        {
            roles.Add((new ArtistCredit(single), ArtistRole.Artist));
        }

        Add(tagged.Composers, ArtistRole.Composer);
        Add(tagged.Conductors, ArtistRole.Conductor);
        Add(tagged.Lyricists, ArtistRole.Lyricist);
        Add(tagged.Arrangers, ArtistRole.Arranger);
        Add(tagged.Remixers, ArtistRole.Remixer);

        var artists = new List<TrackArtist>();
        foreach (var (credit, role) in roles)
        {
            artists.Add(new TrackArtist((await EnsureArtistAsync(library, credit, cancellationToken).ConfigureAwait(false)).Id, role));
        }

        await store.SaveTrackAsync(new TrackDetails(trackId, discNumber)
        {
            ArtistCredit = tagged.Artist,
            Artists = artists,
            Work = tagged.Work,
            MovementName = tagged.MovementName,
            MovementNumber = tagged.MovementNumber,
            MovementCount = tagged.MovementCount,
            Isrc = tagged.Isrc,
            MusicBrainzRecordingId = tagged.RecordingId,
            MusicBrainzTrackId = tagged.ReleaseTrackId,
            Genres = tagged.Genres,
        }, cancellationToken).ConfigureAwait(false);

        void Add(IReadOnlyList<string> names, ArtistRole role) => roles.AddRange(names.Select(name => (new ArtistCredit(name), role)));
    }

    private Task<MusicArtist> EnsureArtistAsync(Library library, ArtistCredit credit, CancellationToken cancellationToken) =>
        store.EnsureArtistAsync(MusicArtist.FromCredit(ids.NewId(), library.Id, credit, time.GetUtcNow()), cancellationToken);

    // An album whose last track moved away goes, with the artists only it credited.
    private async Task RemoveIfEmptyAsync(Library library, Guid albumId, CancellationToken cancellationToken)
    {
        if (await items.GetByIdAsync(albumId, cancellationToken).ConfigureAwait(false) is not { Kind: var kind } album
            || kind != ItemKind.Album
            || (await items.GetChildrenAsync(albumId, cancellationToken).ConfigureAwait(false)).Count > 0)
        {
            return;
        }

        if (await items.DeleteAsync(album.Id, cancellationToken).ConfigureAwait(false))
        {
            await events.PublishAsync(new ItemRemoved(album.Id, library.Id, ItemKind.Album, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        }

        await store.DeleteUnusedArtistsAsync(library.Id, cancellationToken).ConfigureAwait(false);
    }

    private static ExternalIds AlbumExternalIds(ExternalIds current, AlbumIdentity album)
    {
        var values = new Dictionary<string, string>(current.Values, StringComparer.Ordinal);
        Set(values, ExternalIdKeys.Release, album.ReleaseId);
        Set(values, ExternalIdKeys.ReleaseGroup, album.ReleaseGroupId);
        var created = ExternalIds.Create(values);
        return created.IsSuccess ? created.Value : current;
    }

    private static void Set(Dictionary<string, string> values, string key, Guid? id)
    {
        if (id is { } value)
        {
            values[key] = value.ToString("D");
        }
    }

    // The same item with new values; the rest (file, duration, dates, ratings) stays.
    private Result<MediaItem> Rebuild(MediaItem item, string title, int? year, Guid? parentId, int? indexNumber, ExternalIds externalIds) =>
        MediaItem.Create(
            item.Id,
            item.LibraryId,
            item.Kind,
            title,
            item.DateAdded,
            parentId,
            sortTitle: title == item.Title ? item.SortTitle : null,
            year: year,
            rootId: item.RootId,
            path: item.Path,
            durationMs: item.DurationMs,
            externalIds: externalIds,
            ratings: item.Ratings,
            dateModified: Later(item.DateModified, time.GetUtcNow()),
            indexNumber: indexNumber,
            indexNumberEnd: indexNumber is null ? null : item.IndexNumberEnd);

    private static DateTimeOffset Later(DateTimeOffset a, DateTimeOffset b) => a > b ? a : b;
}
