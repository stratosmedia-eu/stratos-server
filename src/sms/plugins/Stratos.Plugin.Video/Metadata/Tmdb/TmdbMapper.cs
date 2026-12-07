// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.RegularExpressions;
using Stratos.Core.Items;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Sdk;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

/// <summary>Maps what TMDb answered to <see cref="ItemMetadata"/>: titles, dates, ratings per country, image references, and ids.</summary>
internal static partial class TmdbMapper
{
    /// <summary>The most images of one role that are passed on; TMDb lists dozens, ordered by votes.</summary>
    public const int MaxImagesPerType = 10;

    /// <summary>The external-identifier key of a film's TMDb collection (lower case, as external identifier keys must be).</summary>
    public const string TmdbCollectionKey = "tmdb_collection";

    // The release type that counts first when a country lists several: theatrical, limited, premiere,
    // physical, digital, TV.
    private static readonly int[] ReleaseTypeOrder = [3, 2, 1, 5, 4, 6];

    /// <summary>Maps a movie.</summary>
    /// <param name="movie">TMDb's movie, with <c>release_dates</c>, <c>images</c>, and <c>external_ids</c> appended.</param>
    /// <param name="imageBaseUrl">The base address of TMDb's image server.</param>
    /// <returns>The metadata.</returns>
    public static ItemMetadata Map(TmdbMovie movie, string imageBaseUrl)
    {
        var premiere = ParseDate(movie.ReleaseDate);
        return new ItemMetadata
        {
            Title = Text(movie.Title),
            OriginalTitle = Different(movie.OriginalTitle, movie.Title),
            Overview = Text(movie.Overview),
            Tagline = Text(movie.Tagline),
            Year = premiere?.Year,
            PremiereDate = premiere,
            RuntimeMs = Minutes(movie.Runtime),
            CommunityRating = Rating(movie),
            Genres = Genres(movie.Genres),
            ContentRatings = MovieRatings(movie.ReleaseDates),
            Images =
            [
                .. Images(imageBaseUrl, ImageType.Primary, movie.PosterPath, movie.Images?.Posters),
                .. Images(imageBaseUrl, ImageType.Backdrop, movie.BackdropPath, movie.Images?.Backdrops),
                .. Images(imageBaseUrl, ImageType.Logo, null, movie.Images?.Logos),
            ],
            ExternalIds = WithCollection(ExternalIds(movie, movie.ImdbId), movie.BelongsToCollection),
            OriginalLanguage = Language(movie.OriginalLanguage),
            Popularity = Popularity(movie.Popularity),
            VoteCount = VoteCount(movie.VoteCount),
            ProductionCountries = Countries(movie.ProductionCountries),
            Studios = Names(movie.ProductionCompanies),
            Keywords = Keywords(movie.Keywords),
        };
    }

    /// <summary>Maps a series.</summary>
    /// <param name="series">TMDb's series, with <c>content_ratings</c>, <c>images</c>, and <c>external_ids</c> appended.</param>
    /// <param name="imageBaseUrl">The base address of TMDb's image server.</param>
    /// <returns>The metadata.</returns>
    public static ItemMetadata Map(TmdbSeries series, string imageBaseUrl)
    {
        var premiere = ParseDate(series.FirstAirDate);
        var lastAir = ParseDate(series.LastAirDate);
        if (lastAir < premiere)
        {
            // A last air date before the first one is TMDb's mistake: only this date is left out.
            lastAir = null;
        }

        return new ItemMetadata
        {
            Title = Text(series.Name),
            OriginalTitle = Different(series.OriginalName, series.Name),
            Overview = Text(series.Overview),
            Tagline = Text(series.Tagline),
            Year = premiere?.Year,
            PremiereDate = premiere,
            RuntimeMs = Minutes(series.EpisodeRunTime?.FirstOrDefault(minutes => minutes > 0)),
            CommunityRating = Rating(series),
            Genres = Genres(series.Genres),
            ContentRatings = SeriesRatings(series.ContentRatings),
            Images =
            [
                .. Images(imageBaseUrl, ImageType.Primary, series.PosterPath, series.Images?.Posters),
                .. Images(imageBaseUrl, ImageType.Backdrop, series.BackdropPath, series.Images?.Backdrops),
                .. Images(imageBaseUrl, ImageType.Logo, null, series.Images?.Logos),
            ],
            ExternalIds = ExternalIds(series, null),
            LastAirDate = lastAir,
            SeriesStatus = SeriesStatus(series.Status),
            OriginalLanguage = Language(series.OriginalLanguage),
            Popularity = Popularity(series.Popularity),
            VoteCount = VoteCount(series.VoteCount),
            ProductionCountries = Countries(series.ProductionCountries),
            Studios = Names(series.ProductionCompanies),
            Networks = Names(series.Networks),
            Keywords = Keywords(series.Keywords),
        };
    }

    /// <summary>Maps a season.</summary>
    /// <param name="season">TMDb's season, with <c>images</c> and <c>external_ids</c> appended.</param>
    /// <param name="imageBaseUrl">The base address of TMDb's image server.</param>
    /// <returns>The metadata.</returns>
    public static ItemMetadata Map(TmdbSeason season, string imageBaseUrl)
    {
        var premiere = ParseDate(season.AirDate);
        return new ItemMetadata
        {
            Title = Text(season.Name),
            Overview = Text(season.Overview),
            Year = premiere?.Year,
            PremiereDate = premiere,
            CommunityRating = Rating(season),
            Images = [.. Images(imageBaseUrl, ImageType.Primary, season.PosterPath, season.Images?.Posters)],
            ExternalIds = ExternalIds(season, null),
        };
    }

    /// <summary>Maps an episode.</summary>
    /// <param name="episode">TMDb's episode, with <c>images</c> and <c>external_ids</c> appended.</param>
    /// <param name="imageBaseUrl">The base address of TMDb's image server.</param>
    /// <returns>The metadata.</returns>
    public static ItemMetadata Map(TmdbEpisode episode, string imageBaseUrl)
    {
        var premiere = ParseDate(episode.AirDate);
        return new ItemMetadata
        {
            Title = Text(episode.Name),
            Overview = Text(episode.Overview),
            Year = premiere?.Year,
            PremiereDate = premiere,
            RuntimeMs = Minutes(episode.Runtime),
            CommunityRating = Rating(episode),
            Images = [.. Images(imageBaseUrl, ImageType.Thumb, episode.StillPath, episode.Images?.Stills)],
            ExternalIds = ExternalIds(episode, null),
        };
    }

    /// <summary>Reads a date the way TMDb writes it.</summary>
    /// <param name="value">A <c>yyyy-MM-dd</c> date; empty or malformed gives <c>null</c>.</param>
    /// <returns>The date, or <c>null</c>.</returns>
    public static DateOnly? ParseDate(string? value) =>
        DateOnly.TryParseExact(value, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out var date) ? date : null;

    private static string? Text(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Different(string? original, string? title)
    {
        var text = Text(original);
        return text is null || string.Equals(text, Text(title), StringComparison.OrdinalIgnoreCase) ? null : text;
    }

    private static long? Minutes(int? minutes) => minutes is > 0 ? minutes.Value * 60_000L : null;

    // TMDb sends 0 for "nobody voted".
    private static double? Rating(TmdbDetails details) =>
        details is { VoteCount: > 0, VoteAverage: > 0 } ? Math.Clamp(details.VoteAverage.Value, 0, 10) : null;

    private static string[] Genres(IReadOnlyList<TmdbGenre>? genres) =>
        [.. (genres ?? []).Select(genre => genre.Name?.Trim()).Where(name => !string.IsNullOrEmpty(name)).Select(name => name!)];

    /// <summary>
    /// The language as TMDb writes it ("en"), in lower case. <c>null</c> when blank, when TMDb says "xx" (no language),
    /// or when it is not a 2- or 3-letter code: <see cref="MediaItemDetails"/> would refuse the whole set for it.
    /// </summary>
    private static string? Language(string? code)
    {
        var language = Text(code)?.ToLowerInvariant();
        if (language is null or "xx" || language.Length is not (2 or 3) || !language.All(char.IsAsciiLetterLower))
        {
            return null;
        }

        return language;
    }

    /// <summary>The ISO 3166-1 alpha-2 codes of the production countries, in upper case and TMDb's order; a code that is not two letters is left out.</summary>
    private static string[] Countries(IReadOnlyList<TmdbCountry>? countries) =>
        [.. (countries ?? [])
            .Select(country => Text(country.Code)?.ToUpperInvariant())
            .OfType<string>()
            .Where(code => code.Length == 2 && code.All(char.IsAsciiLetterUpper))];

    /// <summary>The names of production companies or networks, in TMDb's order; blank names and names the details cannot keep are left out.</summary>
    private static string[] Names(IReadOnlyList<TmdbCompany>? companies) =>
        [.. (companies ?? []).Select(company => Text(company.Name)).OfType<string>().Where(KeepsName).Take(MediaItemDetails.MaxListLength)];

    /// <summary>The keyword names of a title, in TMDb's order; blanks, names the details cannot keep, and repeats (ignoring case) are left out.</summary>
    private static string[] Keywords(TmdbKeywords? keywords)
    {
        IReadOnlyList<TmdbKeyword> words = keywords?.Keywords ?? keywords?.Results ?? [];
        return [.. words
            .Select(word => Text(word.Name))
            .OfType<string>()
            .Where(KeepsName)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(MediaItemDetails.MaxListLength)];
    }

    // The rules of MediaItemDetails for one name. A name that breaks them is dropped alone, not the whole list.
    private static bool KeepsName(string name) => name.Length <= MediaItemDetails.MaxNameLength && !name.Any(char.IsControl);

    // A popularity score is kept when it is a finite, not negative number, as MediaItemDetails requires.
    private static double? Popularity(double? score) => score is { } value && double.IsFinite(value) && value >= 0 ? value : null;

    private static int? VoteCount(int? votes) => votes is >= 0 ? votes : null;

    /// <summary>Maps the status TMDb gives a series to <c>continuing</c> or <c>ended</c>; any other status is unknown.</summary>
    private static string? SeriesStatus(string? status) => Text(status) switch
    {
        "Returning Series" or "In Production" or "Planned" => "continuing",
        "Ended" or "Canceled" => "ended",
        _ => null,
    };

    // The TMDb collection of a film (COLL-02) rides along as one more external identifier.
    private static ExternalIdsDto WithCollection(ExternalIdsDto ids, TmdbCollectionReference? collection) =>
        collection is { Id: > 0 }
            ? new ExternalIdsDto(ids.Values.Append(new KeyValuePair<string, string>(TmdbCollectionKey, collection.Id.ToString(CultureInfo.InvariantCulture))))
            : ids;

    private static ExternalIdsDto ExternalIds(TmdbDetails details, string? imdbOnItem)
    {
        var ids = new Dictionary<string, string>(StringComparer.Ordinal);
        if (details.Id > 0)
        {
            ids[ExternalIdProviders.Tmdb] = details.Id.ToString(CultureInfo.InvariantCulture);
        }

        var imdb = imdbOnItem ?? details.ExternalIds?.ImdbId;
        if (imdb is not null && ImdbId().IsMatch(imdb))
        {
            ids[ExternalIdProviders.Imdb] = imdb;
        }

        if (details.ExternalIds?.TvdbId is > 0)
        {
            ids[ExternalIdProviders.Tvdb] = details.ExternalIds.TvdbId.Value.ToString(CultureInfo.InvariantCulture);
        }

        return new ExternalIdsDto(ids);
    }

    // The certification of a movie, per country, from the release that matters most (theatrical first).
    private static MetadataContentRating[] MovieRatings(TmdbReleaseDates? releaseDates)
    {
        var ratings = new List<MetadataContentRating>();
        foreach (var country in releaseDates?.Results ?? [])
        {
            var certification = (country.ReleaseDates ?? [])
                .Where(release => !string.IsNullOrWhiteSpace(release.Certification))
                .OrderBy(release => Array.IndexOf(ReleaseTypeOrder, release.Type) is var index and >= 0 ? index : ReleaseTypeOrder.Length)
                .Select(release => release.Certification)
                .FirstOrDefault();
            AddRating(ratings, country.Country, certification);
        }

        return Sorted(ratings);
    }

    private static MetadataContentRating[] SeriesRatings(TmdbContentRatings? contentRatings)
    {
        var ratings = new List<MetadataContentRating>();
        foreach (var rating in contentRatings?.Results ?? [])
        {
            AddRating(ratings, rating.Country, rating.Rating);
        }

        return Sorted(ratings);
    }

    private static void AddRating(List<MetadataContentRating> ratings, string? countryCode, string? certification)
    {
        var country = countryCode?.Trim().ToUpperInvariant();
        var label = certification?.Trim();
        if (country is not { Length: 2 } || !country.All(char.IsAsciiLetterUpper)
            || string.IsNullOrEmpty(label) || label.Length > 32
            || ratings.Exists(existing => existing.Country == country))
        {
            return;
        }

        ratings.Add(new MetadataContentRating(country, label, ContentRatingNormalizer.ToMinimumAge(country, label)));
    }

    private static MetadataContentRating[] Sorted(List<MetadataContentRating> ratings) =>
        [.. ratings.OrderBy(rating => rating.Country, StringComparer.Ordinal)];

    // The image TMDb names as the main one goes first; the rest keep TMDb's order (by votes).
    private static IEnumerable<MetadataImage> Images(string baseUrl, ImageType type, string? mainPath, IReadOnlyList<TmdbImage>? images)
    {
        var all = new List<TmdbImage>(images ?? []);
        if (mainPath is not null && !all.Exists(image => image.FilePath == mainPath))
        {
            all.Insert(0, new TmdbImage { FilePath = mainPath });
        }

        return all
            .Where(image => image.FilePath is not null && ImagePath().IsMatch(image.FilePath))
            .DistinctBy(image => image.FilePath)
            .Take(MaxImagesPerType)
            .Select(image => new MetadataImage(type, $"{baseUrl}original{image.FilePath}")
            {
                Language = string.IsNullOrWhiteSpace(image.Language) ? null : image.Language,
                Width = image.Width is > 0 ? image.Width : null,
                Height = image.Height is > 0 ? image.Height : null,
            });
    }

    [GeneratedRegex("^tt[0-9]{1,10}$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ImdbId();

    // "/abc123.jpg": one segment, so appending it to the image server's address cannot point elsewhere.
    [GeneratedRegex("^/[A-Za-z0-9._-]+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ImagePath();
}
