// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Metadata.MusicBrainz;
using Stratos.Plugin.Music.Model;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Music.Stages;

/// <summary>
/// The MusicBrainz part of a music library's metadata stage (MUS-03), after the tags: an album without a release ID is
/// searched by title and album artist; an album with a release ID but no release group is looked up. What is found fills
/// only what the tags left empty (the tags win), and the album's external IDs.
/// </summary>
/// <remarks>
/// An album is handled once per scan, from its first track. When MusicBrainz cannot be reached the stage fails, so the
/// track is retried later with the scan's growing wait; "nothing found" is final until the file changes.
/// </remarks>
/// <param name="items">Loads and saves items.</param>
/// <param name="store">The music tables.</param>
/// <param name="musicBrainz">The MusicBrainz client.</param>
/// <param name="time">The clock.</param>
/// <param name="logger">The log.</param>
internal sealed partial class MusicBrainzStage(
    IMediaItemRepository items,
    IMusicStore store,
    MusicBrainzClient musicBrainz,
    TimeProvider time,
    ILogger<MusicBrainzStage> logger) : IScanStage
{
    private readonly HashSet<Guid> _handled = [];

    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingMetadata;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Music || item.Kind != ItemKind.Track || item.ParentId is not { } albumId
            || !musicBrainz.IsEnabled || _handled.Contains(albumId))
        {
            return Result.Success();
        }

        var details = await store.GetAlbumAsync(albumId, cancellationToken).ConfigureAwait(false);
        var album = await items.GetByIdAsync(albumId, cancellationToken).ConfigureAwait(false);
        if (details is null || album is null || details.MusicBrainzReleaseGroupId is not null)
        {
            _handled.Add(albumId);
            return Result.Success();
        }

        MbRelease? release;
        if (details.MusicBrainzReleaseId is { } releaseId)
        {
            var found = await musicBrainz.GetReleaseAsync(releaseId, cancellationToken).ConfigureAwait(false);
            if (found.IsUnavailable)
            {
                LogUnavailable(album.Title, found.Reason);
                return MusicErrors.LookupUnavailable;
            }

            release = found.Value;
        }
        else
        {
            var searched = await musicBrainz.SearchReleasesAsync(album.Title, details.IsCompilation ? null : details.AlbumArtist, cancellationToken).ConfigureAwait(false);
            if (searched.IsUnavailable)
            {
                LogUnavailable(album.Title, searched.Reason);
                return MusicErrors.LookupUnavailable;
            }

            var trackCount = (await items.GetChildrenAsync(albumId, cancellationToken).ConfigureAwait(false)).Count;
            release = ReleaseMatcher.Pick(searched.Value?.Releases ?? [], album.Title, details.IsCompilation ? null : details.AlbumArtist, trackCount, musicBrainz.Options.MinScore);
        }

        _handled.Add(albumId);
        if (release is null)
        {
            return Result.Success();
        }

        return await ApplyAsync(album, details, release, cancellationToken).ConfigureAwait(false);
    }

    // The tags win: only what they left empty is filled.
    private async Task<Result> ApplyAsync(MediaItem album, AlbumDetails details, MbRelease release, CancellationToken cancellationToken)
    {
        var date = release.Date is { } text && MusicText.IsReleaseDate(text) ? text : null;
        var primaryType = release.ReleaseGroup?.PrimaryType?.ToLowerInvariant() is var type && AlbumPrimaryType.IsKnown(type) ? type : null;
        var updated = details with
        {
            MusicBrainzReleaseId = details.MusicBrainzReleaseId ?? release.Id,
            MusicBrainzReleaseGroupId = details.MusicBrainzReleaseGroupId ?? release.ReleaseGroup?.Id,
            ReleaseDate = details.ReleaseDate ?? date,
            PrimaryType = details.PrimaryType ?? primaryType,
        };
        await store.SaveAlbumAsync(updated, cancellationToken).ConfigureAwait(false);

        var externalIds = new Dictionary<string, string>(album.ExternalIds.Values, StringComparer.Ordinal);
        externalIds[ExternalIdKeys.Release] = (details.MusicBrainzReleaseId ?? release.Id).ToString("D");
        if (updated.MusicBrainzReleaseGroupId is { } group)
        {
            externalIds[ExternalIdKeys.ReleaseGroup] = group.ToString("D");
        }

        var ids = ExternalIds.Create(externalIds);
        var year = album.Year ?? (date is null ? null : int.Parse(date.AsSpan(0, 4), System.Globalization.CultureInfo.InvariantCulture));
        var now = time.GetUtcNow();
        var rebuilt = MediaItem.Create(
            album.Id,
            album.LibraryId,
            album.Kind,
            album.Title,
            album.DateAdded,
            album.ParentId,
            sortTitle: album.SortTitle,
            year: year,
            externalIds: ids.IsSuccess ? ids.Value : album.ExternalIds,
            ratings: album.Ratings,
            dateModified: now > album.DateModified ? now : album.DateModified);
        return rebuilt.IsFailure ? rebuilt.Error : await items.UpdateAsync(rebuilt.Value, cancellationToken).ConfigureAwait(false);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "MusicBrainz could not be asked about the album {Album}: {Reason}. The track is retried later.")]
    private partial void LogUnavailable(string album, string? reason);
}
