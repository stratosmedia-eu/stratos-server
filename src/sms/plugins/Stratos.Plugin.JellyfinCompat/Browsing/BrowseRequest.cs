// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Microsoft.AspNetCore.Http;
using Stratos.Core.Items.Queries;
using Stratos.Sdk;

namespace Stratos.Plugin.JellyfinCompat.Browsing;

/// <summary>
/// Reads the query string of the browse routes (the parameters JFC-R4 lists for the four TV clients) into a
/// <see cref="BrowseQuery"/>. Parameter names are not case-sensitive; a list is a comma-separated value or a repeated parameter.
/// A filter Stratos does not know is ignored, not refused: a client then shows a longer list, never an error.
/// </summary>
internal static class BrowseRequest
{
    /// <summary>The most items one answer holds.</summary>
    public const int MaxLimit = 1000;

    /// <summary>The kinds the compat API shows; the other plugins' kinds (tracks, books) do not appear to Jellyfin clients yet.</summary>
    public static readonly IReadOnlyList<ItemKind> VideoKinds = [ItemKind.Movie, ItemKind.Series, ItemKind.Season, ItemKind.Episode];

    /// <summary>Builds the query of <c>/Items</c> and <c>/Users/{id}/Items</c>.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="profileId">The signed-in profile.</param>
    /// <returns>The query, or <see langword="null"/> when nothing can match (an unknown type).</returns>
    public static BrowseQuery? Items(IQueryCollection query, Guid profileId)
    {
        ArgumentNullException.ThrowIfNull(query);
        var kinds = Kinds(query, VideoKinds);
        if (kinds is null)
        {
            return null;
        }

        var parent = Guid(query, "ParentId");
        if (query.ContainsKey("ParentId") && parent is null)
        {
            return null;
        }

        var ids = List(query, "Ids");
        var parsedIds = ids.Select(id => System.Guid.TryParse(id, out var parsed) ? parsed : (Guid?)null).ToArray();
        if (ids.Count > 0 && parsedIds.All(id => id is null))
        {
            return null;
        }

        return new BrowseQuery
        {
            ProfileId = profileId,
            ParentId = parent,
            Recursive = Flag(query, "Recursive"),
            Kinds = kinds,
            Ids = [.. parsedIds.Where(id => id is not null).Select(id => id!.Value)],
            SearchTerm = query["SearchTerm"].ToString() is { Length: > 0 } term ? term : null,
            Sort = Sort(query),
            Favorite = WantsFavorites(query) ? true : null,
            Played = Played(query),
            Resumable = HasFilter(query, "IsResumable"),
            Genres = [.. PipeList(query, "Genres")],
            Years = [.. List(query, "Years").Select(year => int.TryParse(year, NumberStyles.None, CultureInfo.InvariantCulture, out var parsed) ? parsed : (int?)null).Where(year => year is not null).Select(year => year!.Value)],
            StartIndex = Int(query, "StartIndex") is > 0 and var start ? start : 0,
            Limit = Limit(query, null),
        };
    }

    /// <summary>The kinds a request asks for: <c>IncludeItemTypes</c> (or <paramref name="defaults"/>) without <c>ExcludeItemTypes</c>.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="defaults">The kinds to use when the request names none.</param>
    /// <returns>The kinds, or <see langword="null"/> when none is left and nothing can match.</returns>
    public static IReadOnlyList<ItemKind>? Kinds(IQueryCollection query, IReadOnlyList<ItemKind> defaults)
    {
        ArgumentNullException.ThrowIfNull(query);
        ArgumentNullException.ThrowIfNull(defaults);
        var include = List(query, "IncludeItemTypes");
        var exclude = List(query, "ExcludeItemTypes").SelectMany(KindsOf).ToHashSet();
        var kinds = include.Count == 0 ? defaults : [.. include.SelectMany(KindsOf).Distinct()];
        kinds = [.. kinds.Where(kind => !exclude.Contains(kind))];
        return kinds.Count == 0 ? null : kinds;
    }

    /// <summary>Reads <c>SortBy</c> and <c>SortOrder</c>.</summary>
    /// <param name="query">The query string.</param>
    /// <returns>The sort keys; empty for the title order.</returns>
    public static IReadOnlyList<BrowseSort> Sort(IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);
        var fields = List(query, "SortBy");
        var orders = List(query, "SortOrder");
        var sort = new List<BrowseSort>();
        for (var i = 0; i < fields.Count; i++)
        {
            var descending = (i < orders.Count ? orders[i] : orders.Count > 0 ? orders[^1] : string.Empty).Equals("Descending", StringComparison.OrdinalIgnoreCase);
            switch (fields[i].ToLowerInvariant())
            {
                // Jellyfin builds an episode's sort name from its numbers, so a list "by name" inside a season is in episode order.
                case "sortname" or "name":
                    sort.AddRange([new(BrowseSortField.ParentIndexNumber, descending), new(BrowseSortField.IndexNumber, descending), new(BrowseSortField.Title, descending)]);
                    break;
                case "datecreated":
                    sort.Add(new(BrowseSortField.DateAdded, descending));
                    break;
                case "productionyear":
                    sort.Add(new(BrowseSortField.Year, descending));
                    break;
                case "premieredate":
                    sort.Add(new(BrowseSortField.ReleaseDate, descending));
                    break;
                case "indexnumber":
                    sort.Add(new(BrowseSortField.IndexNumber, descending));
                    break;
                case "parentindexnumber":
                    sort.Add(new(BrowseSortField.ParentIndexNumber, descending));
                    break;
                case "dateplayed":
                    sort.Add(new(BrowseSortField.LastPlayed, descending));
                    break;
                case "playcount":
                    sort.Add(new(BrowseSortField.PlayCount, descending));
                    break;
                case "random":
                    sort.Add(new(BrowseSortField.Random));
                    break;
            }
        }

        return sort;
    }

    /// <summary>Reads the <c>Limit</c> parameter.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="fallback">The limit when the request gives none.</param>
    /// <returns>The limit, at most <see cref="MaxLimit"/>; <paramref name="fallback"/> (capped) when none is given.</returns>
    public static int? Limit(IQueryCollection query, int? fallback)
    {
        ArgumentNullException.ThrowIfNull(query);
        var limit = Int(query, "Limit") is >= 0 and var value ? value : fallback;
        return limit is { } number ? Math.Min(number, MaxLimit) : MaxLimit;
    }

    /// <summary>Reads a list parameter: comma-separated values, repeated or not.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="name">The parameter name.</param>
    /// <returns>The values without empty entries.</returns>
    public static IReadOnlyList<string> List(IQueryCollection query, string name)
    {
        ArgumentNullException.ThrowIfNull(query);
        return [.. query[name].SelectMany(value => (value ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))];
    }

    /// <summary>Reads a boolean parameter.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="name">The parameter name.</param>
    /// <returns><see langword="true"/> only when the parameter is "true".</returns>
    public static bool Flag(IQueryCollection query, string name)
    {
        ArgumentNullException.ThrowIfNull(query);
        return bool.TryParse(query[name].ToString(), out var value) && value;
    }

    /// <summary>Reads an integer parameter.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="name">The parameter name.</param>
    /// <returns>The number, or <see langword="null"/> when missing or not a number.</returns>
    public static int? Int(IQueryCollection query, string name)
    {
        ArgumentNullException.ThrowIfNull(query);
        return int.TryParse(query[name].ToString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : null;
    }

    /// <summary>Reads an identifier parameter, with or without dashes.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="name">The parameter name.</param>
    /// <returns>The identifier, or <see langword="null"/> when missing or malformed.</returns>
    public static Guid? Guid(IQueryCollection query, string name)
    {
        ArgumentNullException.ThrowIfNull(query);
        return System.Guid.TryParse(query[name].ToString(), out var value) ? value : null;
    }

    /// <summary>Reads the <c>GenreIds</c> parameter.</summary>
    /// <param name="query">The query string.</param>
    /// <returns>The identifiers; empty when the parameter is missing. Entries that are no identifier are dropped.</returns>
    public static IReadOnlyList<Guid> GenreIds(IQueryCollection query)
    {
        ArgumentNullException.ThrowIfNull(query);
        return [.. PipeList(query, "GenreIds").Select(id => System.Guid.TryParse(id, out var parsed) ? parsed : (Guid?)null).Where(id => id is not null).Select(id => id!.Value)];
    }

    /// <summary>Reads a list Jellyfin separates with <c>|</c> (genres); a comma is accepted as well when no <c>|</c> is present.</summary>
    /// <param name="query">The query string.</param>
    /// <param name="name">The parameter name.</param>
    /// <returns>The values without empty entries.</returns>
    public static IReadOnlyList<string> PipeList(IQueryCollection query, string name)
    {
        ArgumentNullException.ThrowIfNull(query);
        return [.. query[name].SelectMany(value => (value ?? string.Empty).Split((value ?? string.Empty).Contains('|', StringComparison.Ordinal) ? '|' : ',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))];
    }

    private static bool WantsFavorites(IQueryCollection query) =>
        Flag(query, "IsFavorite") || HasFilter(query, "IsFavorite");

    private static bool HasFilter(IQueryCollection query, string filter) =>
        List(query, "Filters").Any(entry => entry.Equals(filter, StringComparison.OrdinalIgnoreCase));

    // IsPlayed and IsUnplayed in Filters, or the IsPlayed parameter; both asked for at once cancel out like they would match nothing, so no filter.
    private static bool? Played(IQueryCollection query)
    {
        var played = HasFilter(query, "IsPlayed") || (bool.TryParse(query["IsPlayed"].ToString(), out var flag) && flag);
        var unplayed = HasFilter(query, "IsUnplayed") || (bool.TryParse(query["IsPlayed"].ToString(), out var off) && !off);
        return played == unplayed ? null : played;
    }

    private static IEnumerable<ItemKind> KindsOf(string type) => type.ToLowerInvariant() switch
    {
        "movie" => [ItemKind.Movie],
        "series" => [ItemKind.Series],
        "season" => [ItemKind.Season],
        "episode" => [ItemKind.Episode],
        "video" => [ItemKind.Movie, ItemKind.Episode],
        _ => [],
    };
}
