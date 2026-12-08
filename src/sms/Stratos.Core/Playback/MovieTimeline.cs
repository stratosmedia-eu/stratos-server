// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Queries;
using Stratos.Sdk;

namespace Stratos.Core.Playback;

/// <summary>The playable files of a visible film in order, and the conversion between a film position and a file position.</summary>
public sealed class MovieTimeline
{
    private MovieTimeline(Guid filmId, IReadOnlyList<BrowseItem> parts)
    {
        FilmId = filmId;
        Parts = parts;
    }

    /// <summary>Gets the single logical item that owns playback state.</summary>
    public Guid FilmId { get; }

    /// <summary>Gets the playable files in sequence, including the first.</summary>
    public IReadOnlyList<BrowseItem> Parts { get; }

    /// <summary>Gets the total duration when every file's running time is known.</summary>
    public long? DurationMs => Parts.Any(part => part.DurationMs is null)
        ? null
        : Parts.Sum(part => part.DurationMs.GetValueOrDefault());

    /// <summary>Reads the timeline only for a film that has additional available files.</summary>
    /// <param name="queries">The visibility-aware browse query.</param>
    /// <param name="item">The visible film or one of its visible files.</param>
    /// <param name="profileId">The asking profile.</param>
    /// <param name="cancellationToken">Token to cancel the reads.</param>
    /// <returns>The ordered timeline or null for a single file or another item kind.</returns>
    public static async Task<MovieTimeline?> LoadAsync(
        IItemBrowseQueries queries, BrowseItem item, Guid profileId, CancellationToken cancellationToken)
    {
        var film = item.Kind == ItemKind.MoviePart && item.ParentId is { } parent
            ? await queries.GetAsync(parent, profileId, cancellationToken).ConfigureAwait(false)
            : item;
        if (film is null || film.Kind != ItemKind.Movie || film.MoviePartCount < 2)
        {
            return null;
        }

        var page = await queries.QueryAsync(new BrowseQuery
        {
            ProfileId = profileId,
            ParentId = film.Id,
            Kinds = [ItemKind.MoviePart],
            IncludeMovieParts = true,
            IncludeTotalCount = false,
            IncludeFolderTags = false,
            Sort = [new BrowseSort(BrowseSortField.IndexNumber)],
        }, cancellationToken).ConfigureAwait(false);
        if (page.Items.Count == 0)
        {
            return null;
        }

        // If a version sorted before cd1 at scan time, the numbered cd1 is stored as a further file.
        var parts = page.Items[0].IndexNumber == 1 ? page.Items : [film with { DurationMs = film.PlaybackDurationMs }, .. page.Items];
        return parts.Count < 2 ? null : new MovieTimeline(film.Id, parts);
    }

    /// <summary>Resolves the file and local position for a position on the whole film.</summary>
    /// <param name="positionMs">The elapsed time from the start of the film.</param>
    /// <returns>The file and local position. An unknown duration ends the known prefix of the timeline.</returns>
    public (BrowseItem Part, long PositionMs) Locate(long positionMs)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(positionMs);
        foreach (var part in Parts)
        {
            if (part.DurationMs is not { } duration || positionMs < duration || part == Parts[^1])
            {
                return (part, part.DurationMs is { } length ? Math.Min(positionMs, length) : positionMs);
            }

            positionMs -= duration;
        }

        throw new InvalidOperationException("The film timeline has no files.");
    }

    /// <summary>Gets where a part starts on the film timeline.</summary>
    /// <param name="partId">The playable file UUID.</param>
    /// <returns>The sum of the preceding durations, or null if one is unknown or the file is absent.</returns>
    public long? OffsetOf(Guid partId)
    {
        long offset = 0;
        foreach (var part in Parts)
        {
            if (part.Id == partId)
            {
                return offset;
            }

            if (part.DurationMs is not { } duration)
            {
                break;
            }

            offset = checked(offset + duration);
        }

        return null;
    }
}
