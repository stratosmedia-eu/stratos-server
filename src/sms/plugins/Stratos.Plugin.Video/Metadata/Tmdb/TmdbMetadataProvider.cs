// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Sdk;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>
/// Describes movies, series, seasons, and episodes from The Movie Database (DECISIONS.md D-08), with the
/// user's own key. Without a key it answers <see cref="MetadataStatus.Unavailable"/> and sends nothing.
/// </summary>
/// <remarks>
/// <para>
/// <b>Finding the title.</b> A TMDb id on the item wins; then an IMDb or TVDB id (through TMDb's
/// <c>find</c>); then a search by title and year. A wrong year is forgiven by one year when the search
/// with the year finds nothing. Of the search hits the one with the closest title is taken, and none when no title is close
/// enough (<see cref="TitleMatching"/>: stray years and brackets, digits against number words, small typos). A season or an episode is looked up through its series, found the same
/// way, and the season and episode numbers of the identity.
/// </para>
/// <para>
/// <b>Enrichers.</b> They run after the providers have been merged, so each extension sees one combined result.
/// Images are only referenced (absolute https URLs); downloading them is VID-04.
/// </para>
/// <para>
/// The attribution TMDb requires (logo and notice on an About screen) is the clients' job, not this class's.
/// </para>
/// </remarks>
internal sealed partial class TmdbMetadataProvider(TmdbClient client) : IMetadataProvider
{
    /// <summary>The key of the source, and of its identifiers in external IDs.</summary>
    public const string ProviderName = ExternalIdProviders.Tmdb;

    /// <inheritdoc/>
    public string Name => ProviderName;

    /// <inheritdoc/>
    public MediaType MediaType => MediaType.Video;

    /// <summary>Gets the priority: after the sources of local files (<c>.nfo</c>), which come first and win a field.</summary>
    public int Priority => 200;

    /// <inheritdoc/>
    public bool Supports(ItemKind kind) =>
        kind == ItemKind.Movie || kind == ItemKind.Series || kind == ItemKind.Season || kind == ItemKind.Episode;

    /// <inheritdoc/>
    public async Task<MetadataResult> GetMetadataAsync(MetadataRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (client.GetUnavailableReason() is { } reason)
        {
            return MetadataResult.Unavailable(reason);
        }

        var language = TmdbLanguage.Normalize(request.Language);
        var identity = request.Item;
        MetadataResult result;
        if (identity.Kind == ItemKind.Movie)
        {
            result = await DescribeMovieAsync(identity, language, cancellationToken).ConfigureAwait(false);
        }
        else if (identity.Kind == ItemKind.Series)
        {
            result = await DescribeSeriesAsync(identity, language, cancellationToken).ConfigureAwait(false);
        }
        else if (identity.Kind == ItemKind.Season)
        {
            result = await DescribeSeasonAsync(identity, language, cancellationToken).ConfigureAwait(false);
        }
        else if (identity.Kind == ItemKind.Episode)
        {
            result = await DescribeEpisodeAsync(identity, language, cancellationToken).ConfigureAwait(false);
        }
        else
        {
            result = MetadataResult.NotFound();
        }

        return result;
    }

    private async Task<MetadataResult> DescribeMovieAsync(ItemIdentity identity, string language, CancellationToken cancellationToken)
    {
        var (id, failure) = await ResolveIdAsync(isMovie: true, identity, language, cancellationToken).ConfigureAwait(false);
        return failure ?? await DescribeAsync<TmdbMovie>(
            $"movie/{id}", "release_dates,images,external_ids,keywords", language, movie => TmdbMapper.Map(movie, client.ImageBaseUrl), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<MetadataResult> DescribeSeriesAsync(ItemIdentity identity, string language, CancellationToken cancellationToken)
    {
        var (id, failure) = await ResolveIdAsync(isMovie: false, identity, language, cancellationToken).ConfigureAwait(false);
        return failure ?? await DescribeAsync<TmdbSeries>(
            $"tv/{id}", "content_ratings,images,external_ids,keywords", language, series => TmdbMapper.Map(series, client.ImageBaseUrl), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<MetadataResult> DescribeSeasonAsync(ItemIdentity identity, string language, CancellationToken cancellationToken)
    {
        var series = identity.Parent;
        if (series is null || series.Kind != ItemKind.Series || identity.IndexNumber is null or < 0)
        {
            return MetadataResult.NotFound();
        }

        var seasonNumber = identity.IndexNumber.Value;

        var (seriesId, failure) = await ResolveIdAsync(isMovie: false, series, language, cancellationToken).ConfigureAwait(false);
        return failure ?? await DescribeAsync<TmdbSeason>(
            $"tv/{seriesId}/season/{seasonNumber}", "images,external_ids", language, season => TmdbMapper.Map(season, client.ImageBaseUrl), cancellationToken)
            .ConfigureAwait(false);
    }

    private async Task<MetadataResult> DescribeEpisodeAsync(ItemIdentity identity, string language, CancellationToken cancellationToken)
    {
        // Needs the chain episode -> season -> series. A daily show or an absolutely numbered episode has
        // no season number and cannot be looked up this way.
        var season = identity.Parent;
        var series = season?.Parent;
        if (season is null || season.Kind != ItemKind.Season || series is null || series.Kind != ItemKind.Series
            || season.IndexNumber is null or < 0 || identity.IndexNumber is null or < 0)
        {
            return MetadataResult.NotFound();
        }

        var seasonNumber = season.IndexNumber.Value;
        var episodeNumber = identity.IndexNumber.Value;

        var (seriesId, failure) = await ResolveIdAsync(isMovie: false, series, language, cancellationToken).ConfigureAwait(false);
        return failure ?? await DescribeAsync<TmdbEpisode>(
            $"tv/{seriesId}/season/{seasonNumber}/episode/{episodeNumber}", "images,external_ids", language, episode => TmdbMapper.Map(episode, client.ImageBaseUrl), cancellationToken)
            .ConfigureAwait(false);
    }

    // One details request in the preferred language. When it has no description (common for small
    // languages) the description is taken from the English answer of the same title.
    private async Task<MetadataResult> DescribeAsync<T>(
        string path,
        string append,
        string language,
        Func<T, ItemMetadata> map,
        CancellationToken cancellationToken)
        where T : TmdbDetails
    {
        var imageLanguages = string.Join(',', new[] { TmdbLanguage.Primary(language), "en", "null" }.Distinct());
        var response = await client
            .GetAsync<T>($"{path}?language={language}&append_to_response={append}&include_image_language={imageLanguages}", cancellationToken)
            .ConfigureAwait(false);
        if (response.Outcome != TmdbOutcome.Ok)
        {
            return ToResult(response);
        }

        var metadata = map(response.Value!);
        if (metadata.Overview is null && !TmdbLanguage.IsEnglish(language))
        {
            var fallback = await client.GetAsync<T>($"{path}?language={TmdbLanguage.Fallback}", cancellationToken).ConfigureAwait(false);
            if (fallback.Outcome == TmdbOutcome.Ok && !string.IsNullOrWhiteSpace(fallback.Value!.Overview))
            {
                metadata = metadata with { Overview = fallback.Value.Overview.Trim() };
            }
        }

        return MetadataResult.Found(metadata);
    }

    private static MetadataResult ToResult<T>(TmdbResponse<T> response)
        where T : class =>
        response.Outcome == TmdbOutcome.NotFound
            ? MetadataResult.NotFound()
            : MetadataResult.Unavailable(response.Reason ?? "TMDb could not be asked");

    // The TMDb id of a movie or series: the one on the item, else through an IMDb or TVDB id, else by search.
    private async Task<(long Id, MetadataResult? Failure)> ResolveIdAsync(
        bool isMovie,
        ItemIdentity identity,
        string language,
        CancellationToken cancellationToken)
    {
        if (long.TryParse(identity.ExternalIds.Tmdb, NumberStyles.None, CultureInfo.InvariantCulture, out var tmdbId) && tmdbId > 0)
        {
            return (tmdbId, null);
        }

        var imdb = identity.ExternalIds.Imdb;
        var tvdb = identity.ExternalIds.Tvdb;
        var finds = new List<string>(2);
        if (imdb is not null && ImdbId().IsMatch(imdb))
        {
            finds.Add($"find/{imdb}?external_source=imdb_id&language={language}");
        }

        if (!isMovie && tvdb is not null && TvdbId().IsMatch(tvdb))
        {
            finds.Add($"find/{tvdb}?external_source=tvdb_id&language={language}");
        }

        foreach (var find in finds)
        {
            var response = await client.GetAsync<TmdbFindResult>(find, cancellationToken).ConfigureAwait(false);
            if (response.Outcome == TmdbOutcome.Unavailable)
            {
                return (0, ToResult(response));
            }

            var hits = isMovie ? response.Value?.MovieResults : response.Value?.TvResults;
            if (hits is { Count: > 0 })
            {
                return (hits[0].Id, null);
            }
        }

        var searched = await SearchAsync(isMovie, identity, language, cancellationToken).ConfigureAwait(false);
        if (searched.Id != 0 || searched.Failure?.Status == MetadataStatus.Unavailable || !isMovie)
        {
            return searched;
        }

        return await FromCollectionAsync(identity, language, cancellationToken).ConfigureAwait(false);
    }

    // A film with a collection id but no match: pick it from the collection's parts by year (±1). One request per collection, which the
    // client's cache keeps for the rest of the scan. Several parts in that window need a title that is at least half alike.
    private async Task<(long Id, MetadataResult? Failure)> FromCollectionAsync(ItemIdentity identity, string language, CancellationToken cancellationToken)
    {
        var (title, hintYear) = TitleMatching.Clean(identity.Title, plainYearAllowed: false);
        var year = identity.Year ?? hintYear;
        if (year is null
            || !long.TryParse(identity.ExternalIds.Get(TmdbMapper.TmdbCollectionKey), NumberStyles.None, CultureInfo.InvariantCulture, out var collectionId)
            || collectionId <= 0)
        {
            return (0, MetadataResult.NotFound());
        }

        var response = await client.GetAsync<TmdbCollection>($"collection/{collectionId}?language={language}", cancellationToken).ConfigureAwait(false);
        if (response.Outcome != TmdbOutcome.Ok)
        {
            return (0, response.Outcome == TmdbOutcome.NotFound ? MetadataResult.NotFound() : ToResult(response));
        }

        var inYear = (response.Value!.Parts ?? [])
            .Where(part => part.Id > 0 && TmdbMapper.ParseDate(part.ReleaseDate) is { } date && Math.Abs(date.Year - year.Value) <= 1)
            .ToArray();
        if (inYear.Length == 1)
        {
            return (inYear[0].Id, null);
        }

        var wanted = TitleMatching.StripEditions(title);
        var best = inYear
            .Select(part => (Part: part, Score: Math.Max(TitleMatching.Similarity(wanted, part.Title), TitleMatching.Similarity(wanted, part.OriginalTitle))))
            .OrderByDescending(each => each.Score)
            .FirstOrDefault();
        return best.Part is not null && best.Score >= TitleMatching.CollectionPartThreshold ? (best.Part.Id, null) : (0, MetadataResult.NotFound());
    }

    private async Task<(long Id, MetadataResult? Failure)> SearchAsync(
        bool isMovie,
        ItemIdentity identity,
        string language,
        CancellationToken cancellationToken)
    {
        // A folder name is noisy ("Long Way Up 2020)", "Star Trek Deep Space 9"): search with the cleaned title, then with the number
        // spelled the other way, and take only a hit whose title is close to the wanted one (never the first hit blindly, D17).
        var (cleaned, hintYear) = TitleMatching.Clean(identity.Title, plainYearAllowed: !isMovie);
        var year = identity.Year ?? hintYear;

        // A film's edition words ("Extended IMAX") are dropped, and a franchise prefix ("Batman - The Dark Knight") is tried without.
        var title = isMovie ? TitleMatching.StripEditions(cleaned) : cleaned;
        var alternatives = new List<string> { title };
        if (isMovie && TitleMatching.AfterPrefix(title) is { } tail)
        {
            alternatives.Add(tail);
        }

        foreach (var alternative in alternatives)
        {
            foreach (var query in new[] { alternative }.Concat(TitleMatching.Variants(alternative)))
            {
                var (id, failure) = await SearchOnceAsync(isMovie, query, alternative, year, language, cancellationToken).ConfigureAwait(false);
                if (id != 0 || failure?.Status == MetadataStatus.Unavailable)
                {
                    return (id, failure);
                }
            }
        }

        // A typo in the last word makes TMDb's search find nothing: ask with the title minus its last word, in the film's year only, and
        // accept a hit only when its year matches and its title is close.
        if (isMovie && year is { } wantedYear && title.LastIndexOf(' ') is > 0 and var lastSpace)
        {
            var path = $"search/movie?query={Uri.EscapeDataString(title[..lastSpace])}&language={language}&include_adult=false&year={wantedYear}";
            var response = await client.GetAsync<TmdbSearchPage>(path, cancellationToken).ConfigureAwait(false);
            if (response.Outcome != TmdbOutcome.Ok)
            {
                return (0, ToResult(response));
            }

            return (Pick(response.Value!.Results, title, isMovie, wantedYear)?.Id ?? 0, null);
        }

        return (0, MetadataResult.NotFound());
    }

    private async Task<(long Id, MetadataResult? Failure)> SearchOnceAsync(
        bool isMovie,
        string query,
        string wantedTitle,
        int? year,
        string language,
        CancellationToken cancellationToken)
    {
        var kind = isMovie ? "movie" : "tv";
        var yearParameter = isMovie ? "year" : "first_air_date_year";
        var path = $"search/{kind}?query={Uri.EscapeDataString(query)}&language={language}&include_adult=false";

        var withYear = year is { } given ? $"{path}&{yearParameter}={given}" : path;
        var response = await client.GetAsync<TmdbSearchPage>(withYear, cancellationToken).ConfigureAwait(false);
        if (response.Outcome != TmdbOutcome.Ok)
        {
            return (0, ToResult(response));
        }

        var hit = Pick(response.Value!.Results, wantedTitle, isMovie, wantedYear: null);
        if (hit is null && year is { } wanted)
        {
            // The year in a folder name is often one off (release year against premiere year).
            response = await client.GetAsync<TmdbSearchPage>(path, cancellationToken).ConfigureAwait(false);
            if (response.Outcome != TmdbOutcome.Ok)
            {
                return (0, ToResult(response));
            }

            hit = Pick(response.Value!.Results, wantedTitle, isMovie, wanted);
        }

        return (hit?.Id ?? 0, null);
    }

    // The hit whose title is closest to the wanted one, and close enough (TitleMatching.Threshold, or the lower YearGatedThreshold when the year is checked); else none. With a wanted year
    // only hits within one year of it count. On equal scores TMDb's order (relevance) decides.
    private static TmdbSearchHit? Pick(IReadOnlyList<TmdbSearchHit>? hits, string title, bool isMovie, int? wantedYear)
    {
        TmdbSearchHit? best = null;
        var bestScore = wantedYear is null ? TitleMatching.Threshold : TitleMatching.YearGatedThreshold;
        foreach (var hit in hits ?? [])
        {
            if (hit.Id <= 0
                || (wantedYear is { } wanted
                    && !(TmdbMapper.ParseDate(isMovie ? hit.ReleaseDate : hit.FirstAirDate) is { } date && Math.Abs(date.Year - wanted) <= 1)))
            {
                continue;
            }

            var score = Math.Max(
                TitleMatching.Similarity(title, isMovie ? hit.Title : hit.Name),
                TitleMatching.Similarity(title, isMovie ? hit.OriginalTitle : hit.OriginalName));
            if (score > bestScore || (best is null && score >= bestScore))
            {
                best = hit;
                bestScore = score;
            }
        }

        return best;
    }

    [GeneratedRegex("^tt[0-9]{1,10}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ImdbId();

    [GeneratedRegex("^[0-9]{1,12}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TvdbId();
}
