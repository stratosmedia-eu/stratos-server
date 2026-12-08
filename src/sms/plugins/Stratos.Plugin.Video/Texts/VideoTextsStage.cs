// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Items.Texts;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Core.Scanning;
using Stratos.Core.Storage;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Metadata.Local;
using Stratos.Plugin.Video.Metadata.Tmdb;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Video.Texts;

/// <summary>
/// The metadata phase for the texts of films, series, seasons, and episodes (VID-07, GAPS #91): asks the metadata providers
/// for overview, tagline, original title, community rating, and genres, and stores what it finds, so the detail page can show it.
/// </summary>
/// <remarks>
/// <para>
/// <b>Order.</b> Providers are asked in priority order, so a local <c>.nfo</c> comes before TMDb. Each field comes from the
/// first provider that has it; the stored <c>source</c> is the provider of the overview (or of the first field found).
/// The local files are read on every scan, so an edited <c>.nfo</c> shows after a rescan. TMDb is asked only when the item
/// has no stored texts, or its stored TMDb texts are older than <see cref="RefreshAfter"/> (VID-02.5), or the item has no
/// TMDb id yet (GAPS #144), or the files did not fill the overview and the genres.
/// </para>
/// <para>
/// <b>Nothing found is not an error.</b> A provider without a key, an unreachable provider, or an unknown title leaves the
/// stored texts as they were. An item that has no texts afterwards is tried again by a later scan, after 1 hour, 6 hours, then
/// daily (<see cref="MetadataRetrySchedule"/>, GAPS #101); an item an admin asked to refresh ignores the 6-month freshness. Home videos are never looked up (HOMEVID).
/// </para>
/// </remarks>
/// <param name="items">Loads the item's parents.</param>
/// <param name="providers">Every metadata provider; the ones for video are used.</param>
/// <param name="store">Keeps the texts.</param>
/// <param name="clock">The clock; stamps the fetch time.</param>
/// <param name="scan">Keeps how often the lookup of an item found nothing (GAPS #101).</param>
/// <param name="refresh">The items an admin asked to look up again.</param>
/// <param name="enrichment">Runs video metadata enrichers on the values merged from providers.</param>
internal sealed class VideoTextsStage(
    IMediaItemRepository items,
    IEnumerable<IMetadataProvider> providers,
    IItemTextStore store,
    TimeProvider clock,
    IScanStore scan,
    MetadataRefreshRequests refresh,
    VideoMetadataEnrichment? enrichment = null) : IScanStage
{
    /// <summary>Gets how long TMDb texts count as fresh (VID-02.5).</summary>
    public static readonly TimeSpan RefreshAfter = TimeSpan.FromDays(183);

    private readonly HashSet<Guid> _handled = [];

    // Series this run asked TMDb about that still have no TMDb id: their episodes count as unmatched, so a later scan asks again
    // (GAPS #101), even when an episode has texts of its own (a local .nfo).
    private readonly HashSet<Guid> _seriesWithoutTmdb = [];

    /// <inheritdoc/>
    public ScanPhase Phase => ScanPhase.FetchingMetadata;

    /// <inheritdoc/>
    public async Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(library);
        ArgumentNullException.ThrowIfNull(item);
        if (library.MediaType != MediaType.Video || library.Content == LibraryContent.HomeVideos || item.Kind == ItemKind.MoviePart)
        {
            return Result.Success();
        }

        var seriesUnmatched = false;
        if (item.Kind == ItemKind.Episode && item.Path is { } path)
        {
            // The folders above the episode's file belong to its season and series.
            var folder = Parent(path);
            var parent = item.ParentId is { } parentId ? await items.GetByIdAsync(parentId, cancellationToken).ConfigureAwait(false) : null;
            if (parent?.Kind == ItemKind.Season)
            {
                var series = parent.ParentId is { } seriesId ? await items.GetByIdAsync(seriesId, cancellationToken).ConfigureAwait(false) : null;
                if (series is not null)
                {
                    var seriesResult = await FetchContainerAsync(series, Parent(folder), item.RootId, cancellationToken).ConfigureAwait(false);
                    if (seriesResult.IsFailure)
                    {
                        return seriesResult;
                    }

                    seriesUnmatched = _seriesWithoutTmdb.Contains(series.Id);
                }

                var seasonResult = await FetchContainerAsync(parent, folder, item.RootId, cancellationToken).ConfigureAwait(false);
                if (seasonResult.IsFailure)
                {
                    return seasonResult;
                }
            }
            else if (parent?.Kind == ItemKind.Series)
            {
                var seriesResult = await FetchContainerAsync(parent, folder, item.RootId, cancellationToken).ConfigureAwait(false);
                if (seriesResult.IsFailure)
                {
                    return seriesResult;
                }

                seriesUnmatched = _seriesWithoutTmdb.Contains(parent.Id);
            }
        }

        var fetched = await FetchAsync(item, item.Path, item.RootId, cancellationToken).ConfigureAwait(false);
        if (fetched.IsFailure)
        {
            return fetched.Error;
        }

        await RecordLookupAsync(item, fetched.Value && !seriesUnmatched, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    // A container is handled once per run.
    private Task<Result> FetchContainerAsync(MediaItem container, string folder, Guid? rootId, CancellationToken cancellationToken) =>
        _handled.Add(container.Id) ? FetchContainerCoreAsync(container, folder, rootId, cancellationToken) : Task.FromResult(Result.Success());

    private async Task<Result> FetchContainerCoreAsync(MediaItem container, string folder, Guid? rootId, CancellationToken cancellationToken)
    {
        var fetched = await FetchAsync(container, folder, rootId, cancellationToken).ConfigureAwait(false);
        return fetched.IsFailure ? fetched.Error : Result.Success();
    }

    // Counts a lookup that left the item without texts, or clears the count of one that matched (only files have a row).
    private async Task RecordLookupAsync(MediaItem item, bool matched, CancellationToken cancellationToken)
    {
        var attempts = await scan.GetLookupAttemptsAsync(item.Id, cancellationToken).ConfigureAwait(false);
        if (matched)
        {
            if (attempts > 0)
            {
                await scan.SetLookupAsync(item.Id, 0, null, cancellationToken).ConfigureAwait(false);
            }

            return;
        }

        attempts++;
        await scan.SetLookupAsync(item.Id, attempts, MetadataRetrySchedule.NextAttemptAt(clock.GetUtcNow(), attempts), cancellationToken).ConfigureAwait(false);
    }

    // Returns whether the item has texts afterwards (found now, or stored before).
    private async Task<Result<bool>> FetchAsync(MediaItem item, string? path, Guid? rootId, CancellationToken cancellationToken)
    {
        var stored = await store.GetAsync(item.Id, cancellationToken).ConfigureAwait(false);
        var now = clock.GetUtcNow();
        // Fresh only when the item also carries its TMDb id: texts fetched before the id was kept (GAPS #144) are asked again once.
        // An item that still shows its file name asks TMDb again (VID-09, GAPS #151), unless the .nfo gives the title.
        var tmdbFresh = !refresh.IsRequested(item.Id) && !TitleIsFileName(item) && stored is { Source: ExternalIdProviders.Tmdb } && now - stored.FetchedAt < RefreshAfter
            && item.ExternalIds.Get(ExternalIdProviders.Tmdb) is not null;
        var request = new MetadataRequest(await IdentityAsync(item, cancellationToken).ConfigureAwait(false)) { RootId = rootId, Path = path };

        string? overview = null;
        string? tagline = null;
        string? originalTitle = null;
        double? rating = null;
        IReadOnlyList<string> genres = [];
        string? overviewSource = null;
        string? firstSource = null;
        bool tmdbMatched = false;
        ItemMetadata? tmdbMetadata = null;
        ItemMetadata? localMetadata = null;
        var providerFound = false;
        var foundIds = ExternalIdsDto.Empty;

        foreach (var provider in providers.Where(each => each.MediaType == MediaType.Video && each.Supports(item.Kind)).OrderBy(each => each.Priority))
        {
            // .nfo first, fewest calls (VID-09): TMDb is not asked when the files gave the overview and the genres or the date,
            // unless the item still shows its file name and the files gave no title.
            var titleKnown = !TitleIsFileName(item) || NfoTitle(item, localMetadata) is not null;
            if ((overview is not null && titleKnown && (genres.Count > 0 || localMetadata?.PremiereDate is not null)) || (provider.Name == ExternalIdProviders.Tmdb && tmdbFresh && stored is not null))
            {
                break;
            }

            var answer = await provider.GetMetadataAsync(request, cancellationToken).ConfigureAwait(false);
            if (answer.Status == MetadataStatus.Unavailable && provider.Name == "local")
            {
                // The share cannot be read now; retry with a growing wait, as the images phase does.
                return Error.Unexpected("texts.localUnavailable", answer.Reason ?? "The files next to the item cannot be read now.");
            }

            if (!answer.IsFound || answer.Metadata is not { } found)
            {
                continue;
            }

            providerFound = true;

            // Union of ids (GAPS #27): the item's own ids win, then the first provider that has one. A local id lets TMDb look up directly.
            foundIds = Union(foundIds, found.ExternalIds);
            request = request with { Item = request.Item with { ExternalIds = Union(request.Item.ExternalIds, found.ExternalIds) } };
            if (string.Equals(provider.Name, LocalMetadataProvider.ProviderName, StringComparison.OrdinalIgnoreCase))
            {
                localMetadata = found;
            }

            if (string.Equals(provider.Name, ExternalIdProviders.Tmdb, StringComparison.OrdinalIgnoreCase))
            {
                tmdbMatched = true;
                tmdbMetadata = found;
            }

            var before = (overview, tagline, originalTitle, rating, genres.Count);
            overview ??= Text(found.Overview);
            tagline ??= Text(found.Tagline);
            originalTitle ??= Text(found.OriginalTitle);
            rating ??= ValidRating(found.CommunityRating);
            if (genres.Count == 0)
            {
                genres = [.. found.Genres.Select(Text).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
            }

            if (before.overview is null && overview is not null)
            {
                overviewSource = provider.Name;
            }

            if (before != (overview, tagline, originalTitle, rating, genres.Count))
            {
                firstSource ??= provider.Name;
            }
        }

        if (providerFound && enrichment is not null)
        {
            var merged = (tmdbMetadata ?? ItemMetadata.Empty) with
            {
                Overview = overview,
                Tagline = tagline,
                OriginalTitle = originalTitle,
                CommunityRating = rating,
                Genres = genres,
            };
            merged = await enrichment.EnrichAsync(request, merged, cancellationToken).ConfigureAwait(false);
            overview = Text(merged.Overview);
            tagline = Text(merged.Tagline);
            originalTitle = Text(merged.OriginalTitle);
            rating = merged.CommunityRating;
            genres = [.. merged.Genres.Select(Text).OfType<string>().Distinct(StringComparer.OrdinalIgnoreCase)];
            if (tmdbMatched)
            {
                tmdbMetadata = merged;
            }
        }

        // One write for the match: the title and ids (series, seasons, episodes; a film keeps its own title but gets its ids, GAPS #144)
        // and the details (VID-08.1, films and series).
        var changed = item;
        if (providerFound && (item.Kind == ItemKind.Series || item.Kind == ItemKind.Season || item.Kind == ItemKind.Episode || item.Kind == ItemKind.Movie)
            && ApplyMatch(item, tmdbMetadata, localMetadata, foundIds, now) is { } matched)
        {
            changed = matched;
        }

        if (item.Kind == ItemKind.Series && !tmdbMatched && changed.ExternalIds.Get(ExternalIdProviders.Tmdb) is null)
        {
            _seriesWithoutTmdb.Add(item.Id);
        }

        if ((tmdbMetadata is not null || localMetadata is not null) && ApplyDetails(item, changed, tmdbMetadata, localMetadata) is { } detailed)
        {
            changed = detailed;
        }

        if (!ReferenceEquals(changed, item))
        {
            var updateResult = await items.UpdateAsync(changed, cancellationToken).ConfigureAwait(false);
            if (updateResult.IsFailure)
            {
                return updateResult.Error;
            }
        }

        var source = overviewSource ?? firstSource;
        if (source is null)
        {
            return tmdbMatched || stored is not null;
        }

        // A fetch that found less than what is stored (TMDb down, a removed .nfo) never erases the stored texts.
        var texts = new ItemTexts(item.Id, overview ?? stored?.Overview, tagline ?? stored?.Tagline, originalTitle ?? stored?.OriginalTitle, rating ?? ValidRating(stored?.CommunityRating), genres.Count > 0 ? genres : stored?.Genres ?? [], source, now);
        await store.SetAsync(texts, cancellationToken).ConfigureAwait(false);
        return true;
    }

    private static double? ValidRating(double? rating) => rating is { } value && double.IsFinite(value) && value is >= 0 and <= 10 ? value : null;

    /// <summary>
    /// Copies the VID-08.1 details of the local files and of a TMDb answer to a film, series, or episode, and what the
    /// <c>.nfo</c> says besides (VID-09): the running time when the probe has none, the year, and the certifications. The files come
    /// first, TMDb fills what they lack. A value neither gives keeps the stored one, so a fetch that found less never erases what is there.
    /// </summary>
    /// <param name="original">The item as stored.</param>
    /// <param name="item">The item with the title and ids the match gave (the original when it gave none).</param>
    /// <param name="tmdb">What TMDb answered, if it was asked.</param>
    /// <param name="local">What the files next to the item say, if there are any.</param>
    /// <returns>The item with the details, or <c>null</c> when its kind has no such details or nothing changes.</returns>
    private static MediaItem? ApplyDetails(MediaItem original, MediaItem item, ItemMetadata? tmdb, ItemMetadata? local)
    {
        // The stored values come from the original item; ApplyMatch's copy carries the new title and ids but not the details.
        var isMovie = item.Kind == ItemKind.Movie;
        var isSeries = item.Kind == ItemKind.Series;
        var isEpisode = item.Kind == ItemKind.Episode;
        if (!isMovie && !isSeries && !isEpisode)
        {
            return null;
        }

        tmdb ??= ItemMetadata.Empty;
        local ??= ItemMetadata.Empty;
        var date = local.PremiereDate ?? tmdb.PremiereDate;
        var firstAirDate = isSeries ? date ?? original.FirstAirDate : original.FirstAirDate;
        var lastAirDate = isSeries ? tmdb.LastAirDate ?? original.LastAirDate : original.LastAirDate;
        if (lastAirDate < firstAirDate)
        {
            // A stored last date that the new first date passes is left out; the other details still save.
            lastAirDate = null;
        }

        var details = MediaItemDetails.Create(
            releaseDate: isMovie ? date ?? original.ReleaseDate : original.ReleaseDate,
            firstAirDate: firstAirDate,
            lastAirDate: lastAirDate,
            seriesStatus: isSeries ? tmdb.SeriesStatus ?? original.SeriesStatus : original.SeriesStatus,
            originalLanguage: tmdb.OriginalLanguage ?? original.OriginalLanguage,
            edition: original.Edition,
            popularity: tmdb.Popularity ?? original.Popularity,
            voteCount: tmdb.VoteCount ?? original.VoteCount,
            productionCountries: tmdb.ProductionCountries.Count > 0 ? tmdb.ProductionCountries : original.ProductionCountries,
            studios: tmdb.Studios.Count > 0 ? tmdb.Studios : original.Studios,
            networks: tmdb.Networks.Count > 0 ? tmdb.Networks : original.Networks,
            keywords: tmdb.Keywords.Count > 0 ? tmdb.Keywords : original.Keywords,
            episodeAirDate: isEpisode ? date ?? original.EpisodeAirDate : original.EpisodeAirDate);
        if (details.IsFailure)
        {
            return null;
        }

        // Certifications from the .nfo for countries the item has none for; the running time only when the probe gave none.
        var ratings = original.Ratings.ToList();
        foreach (var each in local.ContentRatings)
        {
            if (ratings.TrueForAll(rating => !string.Equals(rating.Country, each.Country, StringComparison.OrdinalIgnoreCase))
                && ContentRating.Create(each.Country, each.Certification, each.MinimumAge) is { IsSuccess: true } rating)
            {
                ratings.Add(rating.Value);
            }
        }

        var durationMs = original.DurationMs ?? local.RuntimeMs;
        var year = original.Year ?? local.Year ?? date?.Year;
        if (year is < 1 or > 9999)
        {
            year = original.Year;
        }

        var detailed = item.WithDetails(details.Value);
        if (ratings.Count == original.Ratings.Count && durationMs == original.DurationMs && year == original.Year)
        {
            return detailed;
        }

        var full = MediaItem.Create(
            item.Id, item.LibraryId, item.Kind, item.Title, item.DateAdded, parentId: item.ParentId, sortTitle: item.SortTitle, year: year,
            rootId: item.RootId, path: item.Path, durationMs: durationMs, externalIds: item.ExternalIds, ratings: ratings,
            dateModified: item.DateModified, indexNumber: item.IndexNumber, indexNumberEnd: item.IndexNumberEnd, details: details.Value);
        return full.IsSuccess ? full.Value : detailed;
    }

    // True when the item's title is still its file's name (the scanner's fallback), which is what a missing title looks like.
    private static bool TitleIsFileName(MediaItem item)
    {
        if ((item.Kind != ItemKind.Episode && item.Kind != ItemKind.Movie) || item.Path is not { } path)
        {
            return false;
        }

        var name = StoragePath.GetName(path);
        return string.Equals(item.Title, Path.GetFileNameWithoutExtension(name), StringComparison.OrdinalIgnoreCase)
            || string.Equals(item.Title, name, StringComparison.OrdinalIgnoreCase);
    }

    // The title the .nfo gives: none for a season, whose reader falls back to "Season N".
    private static string? NfoTitle(MediaItem item, ItemMetadata? local) =>
        item.Kind == ItemKind.Season ? null : Text(local?.Title);

    /// <summary>
    /// Merges two id sets: <paramref name="preferred"/> keeps every id it has, <paramref name="other"/> adds the providers it lacks.
    /// </summary>
    /// <param name="preferred">The ids that win.</param>
    /// <param name="other">The ids that fill gaps.</param>
    /// <returns>The union.</returns>
    internal static ExternalIdsDto Union(ExternalIdsDto preferred, ExternalIdsDto other)
    {
        Dictionary<string, string>? merged = null;
        foreach (var (provider, id) in other.Values)
        {
            if (!string.IsNullOrWhiteSpace(id) && !preferred.Values.ContainsKey(provider))
            {
                (merged ??= new Dictionary<string, string>(preferred.Values, StringComparer.Ordinal))[provider] = id.Trim();
            }
        }

        return merged is null ? preferred : new ExternalIdsDto(merged);
    }

    // The title comes from TMDb when it matched; the ids are the union of what the providers found. The stored ids win a conflict
    // except the TMDb ones the TMDb answer confirms (as before).
    private static MediaItem? ApplyMatch(MediaItem item, ItemMetadata? tmdb, ItemMetadata? local, ExternalIdsDto found, DateTimeOffset now)
    {
        // Order (VID-09): the .nfo title, then TMDb's (not for a film), then what the item has (a file name at worst).
        var displayTitle = NfoTitle(item, local) ?? (tmdb is null || item.Kind == ItemKind.Movie ? item.Title : Text(tmdb.Title) ?? item.Title);
        var ids = new Dictionary<string, string>(item.ExternalIds.Values, StringComparer.Ordinal);
        foreach (var (provider, id) in (tmdb?.ExternalIds ?? ExternalIdsDto.Empty).Values)
        {
            if (provider is ExternalIdProviders.Tmdb or ExternalIdProviders.Imdb or ExternalIdProviders.Tvdb && !string.IsNullOrWhiteSpace(id))
            {
                ids[provider] = id.Trim();
            }
        }

        foreach (var (provider, id) in found.Values)
        {
            if (provider is ExternalIdProviders.Tmdb or ExternalIdProviders.Imdb or ExternalIdProviders.Tvdb && !string.IsNullOrWhiteSpace(id))
            {
                ids.TryAdd(provider, id.Trim());
            }
        }

        var externalIdsResult = ExternalIds.Create(ids);
        if (externalIdsResult.IsFailure)
        {
            return null;
        }

        var externalIds = externalIdsResult.Value;
        var sortTitle = string.Equals(item.SortTitle, item.Title, StringComparison.Ordinal)
            ? Text(local?.SortTitle) ?? displayTitle
            : item.SortTitle;
        var titleChanged = !string.Equals(displayTitle, item.Title, StringComparison.Ordinal)
            || !string.Equals(sortTitle, item.SortTitle, StringComparison.Ordinal);
        var idsChanged = !externalIds.Equals(item.ExternalIds);
        if (!titleChanged && !idsChanged)
        {
            return null;
        }

        var changed = MediaItem.Create(
            item.Id,
            item.LibraryId,
            item.Kind,
            displayTitle,
            item.DateAdded,
            parentId: item.ParentId,
            sortTitle: sortTitle,
            year: item.Year,
            rootId: item.RootId,
            path: item.Path,
            durationMs: item.DurationMs,
            externalIds: externalIds,
            ratings: item.Ratings,
            dateModified: now,
            indexNumber: item.IndexNumber,
            indexNumberEnd: item.IndexNumberEnd);

        return changed.IsSuccess ? changed.Value : null;
    }

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private async Task<ItemIdentity> IdentityAsync(MediaItem item, CancellationToken cancellationToken)
    {
        var parent = item.ParentId is { } parentId && await items.GetByIdAsync(parentId, cancellationToken).ConfigureAwait(false) is { } found
            ? await IdentityAsync(found, cancellationToken).ConfigureAwait(false)
            : null;
        return new ItemIdentity(item.Kind, item.Title)
        {
            Year = item.Year,
            IndexNumber = item.IndexNumber,
            IndexNumberEnd = item.IndexNumberEnd,
            ExternalIds = new ExternalIdsDto(item.ExternalIds.Values),
            Parent = parent,
        };
    }

    private static string Parent(string path)
    {
        var cut = path.LastIndexOf(StoragePath.Separator);
        return cut < 0 ? StoragePath.Root : path[..cut];
    }
}
