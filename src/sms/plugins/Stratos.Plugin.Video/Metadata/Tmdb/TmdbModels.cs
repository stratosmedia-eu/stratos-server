// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json;
using System.Text.Json.Serialization;

namespace Stratos.Plugin.Video.Metadata.Tmdb;

// The parts of TMDb's JSON that the provider reads (https://developer.themoviedb.org/reference), written
// from the documented response shapes. Every field is optional: TMDb leaves fields out or sends null.

/// <summary>How the JSON of TMDb is read: <c>snake_case</c> names, numbers that may arrive as strings.</summary>
internal static class TmdbJson
{
    public static JsonSerializerOptions Options { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        NumberHandling = JsonNumberHandling.AllowReadingFromString,
    };
}

internal sealed record TmdbSearchPage
{
    public IReadOnlyList<TmdbSearchHit>? Results { get; init; }
}

internal sealed record TmdbSearchHit
{
    public long Id { get; init; }

    // Movies use Title/OriginalTitle/ReleaseDate, series Name/OriginalName/FirstAirDate.
    public string? Title { get; init; }

    public string? OriginalTitle { get; init; }

    public string? ReleaseDate { get; init; }

    public string? Name { get; init; }

    public string? OriginalName { get; init; }

    public string? FirstAirDate { get; init; }
}

internal sealed record TmdbFindResult
{
    public IReadOnlyList<TmdbSearchHit>? MovieResults { get; init; }

    public IReadOnlyList<TmdbSearchHit>? TvResults { get; init; }
}

internal sealed record TmdbGenre
{
    public string? Name { get; init; }
}

internal sealed record TmdbExternalIds
{
    public string? ImdbId { get; init; }

    public long? TvdbId { get; init; }
}

internal sealed record TmdbImage
{
    public string? FilePath { get; init; }

    public int? Width { get; init; }

    public int? Height { get; init; }

    [JsonPropertyName("iso_639_1")]
    public string? Language { get; init; }
}

internal sealed record TmdbImages
{
    public IReadOnlyList<TmdbImage>? Posters { get; init; }

    public IReadOnlyList<TmdbImage>? Backdrops { get; init; }

    public IReadOnlyList<TmdbImage>? Logos { get; init; }

    public IReadOnlyList<TmdbImage>? Stills { get; init; }
}

/// <summary>The part of a movie, series, season, or episode answer that all four share.</summary>
internal abstract record TmdbDetails
{
    public long Id { get; init; }

    public string? Overview { get; init; }

    public string? Tagline { get; init; }

    public double? VoteAverage { get; init; }

    public int? VoteCount { get; init; }

    public double? Popularity { get; init; }

    public TmdbImages? Images { get; init; }

    public TmdbExternalIds? ExternalIds { get; init; }
}

/// <summary>A production country, as TMDb lists it: the ISO 3166-1 code and the name.</summary>
internal sealed record TmdbCountry
{
    [JsonPropertyName("iso_3166_1")]
    public string? Code { get; init; }

    public string? Name { get; init; }
}

/// <summary>A production company or a network.</summary>
internal sealed record TmdbCompany
{
    public string? Name { get; init; }
}

/// <summary>A keyword TMDb attaches to a title.</summary>
internal sealed record TmdbKeyword
{
    public string? Name { get; init; }
}

/// <summary>The keywords of a title. A film answers with <c>keywords</c>, a series with <c>results</c>.</summary>
internal sealed record TmdbKeywords
{
    public IReadOnlyList<TmdbKeyword>? Keywords { get; init; }

    public IReadOnlyList<TmdbKeyword>? Results { get; init; }
}

internal sealed record TmdbMovie : TmdbDetails
{
    public string? Title { get; init; }

    public string? OriginalTitle { get; init; }

    public string? ImdbId { get; init; }

    public string? ReleaseDate { get; init; }

    public int? Runtime { get; init; }

    public string? PosterPath { get; init; }

    public string? BackdropPath { get; init; }

    public IReadOnlyList<TmdbGenre>? Genres { get; init; }

    public TmdbReleaseDates? ReleaseDates { get; init; }

    // The collection the film belongs to ("Minions Collection"), when TMDb has one.
    public TmdbCollectionReference? BelongsToCollection { get; init; }

    public string? OriginalLanguage { get; init; }

    public IReadOnlyList<TmdbCountry>? ProductionCountries { get; init; }

    public IReadOnlyList<TmdbCompany>? ProductionCompanies { get; init; }

    public TmdbKeywords? Keywords { get; init; }
}

internal sealed record TmdbCollectionReference
{
    public long Id { get; init; }
}

// GET collection/{id}: what a new automatic collection takes over.
internal sealed record TmdbCollection
{
    public long Id { get; init; }

    public string? Name { get; init; }

    public string? Overview { get; init; }

    public string? PosterPath { get; init; }

    public string? BackdropPath { get; init; }

    // The films of the collection (title, release date), used to find a film that the search did not.
    public IReadOnlyList<TmdbSearchHit>? Parts { get; init; }
}

internal sealed record TmdbReleaseDates
{
    public IReadOnlyList<TmdbCountryReleases>? Results { get; init; }
}

internal sealed record TmdbCountryReleases
{
    [JsonPropertyName("iso_3166_1")]
    public string? Country { get; init; }

    public IReadOnlyList<TmdbRelease>? ReleaseDates { get; init; }
}

internal sealed record TmdbRelease
{
    public string? Certification { get; init; }

    // 1 premiere, 2 limited theatrical, 3 theatrical, 4 digital, 5 physical, 6 TV.
    public int Type { get; init; }
}

internal sealed record TmdbSeries : TmdbDetails
{
    public string? Name { get; init; }

    public string? OriginalName { get; init; }

    public string? FirstAirDate { get; init; }

    public IReadOnlyList<int>? EpisodeRunTime { get; init; }

    public string? PosterPath { get; init; }

    public string? BackdropPath { get; init; }

    public IReadOnlyList<TmdbGenre>? Genres { get; init; }

    public TmdbContentRatings? ContentRatings { get; init; }

    public string? OriginalLanguage { get; init; }

    public string? LastAirDate { get; init; }

    public string? Status { get; init; }

    public IReadOnlyList<TmdbCountry>? ProductionCountries { get; init; }

    public IReadOnlyList<TmdbCompany>? ProductionCompanies { get; init; }

    public IReadOnlyList<TmdbCompany>? Networks { get; init; }

    public TmdbKeywords? Keywords { get; init; }
}

internal sealed record TmdbContentRatings
{
    public IReadOnlyList<TmdbContentRating>? Results { get; init; }
}

internal sealed record TmdbContentRating
{
    [JsonPropertyName("iso_3166_1")]
    public string? Country { get; init; }

    public string? Rating { get; init; }
}

internal sealed record TmdbSeason : TmdbDetails
{
    public string? Name { get; init; }

    public string? AirDate { get; init; }

    public string? PosterPath { get; init; }
}

internal sealed record TmdbEpisode : TmdbDetails
{
    public string? Name { get; init; }

    public string? AirDate { get; init; }

    public int? Runtime { get; init; }

    public string? StillPath { get; init; }
}

// The credits of a film or series (https://developer.themoviedb.org/reference/movie-credits).

internal sealed record TmdbCredits
{
    public IReadOnlyList<TmdbCastMember>? Cast { get; init; }

    public IReadOnlyList<TmdbCrewMember>? Crew { get; init; }
}

internal sealed record TmdbCastMember
{
    public long Id { get; init; }

    public string? Name { get; init; }

    public string? Character { get; init; }

    public int Order { get; init; }

    public string? ProfilePath { get; init; }
}

internal sealed record TmdbCrewMember
{
    public long Id { get; init; }

    public string? Name { get; init; }

    public string? Job { get; init; }

    public string? Department { get; init; }

    public string? ProfilePath { get; init; }
}

/// <summary>The person details TMDb returns for <c>person/{id}</c> (VID-08.2c).</summary>
internal sealed record TmdbPersonDetails
{
    public string? Name { get; init; }

    public string? Biography { get; init; }

    public string? Birthday { get; init; }

    public string? Deathday { get; init; }

    public string? PlaceOfBirth { get; init; }

    public string? KnownForDepartment { get; init; }

    public string? ImdbId { get; init; }
}
