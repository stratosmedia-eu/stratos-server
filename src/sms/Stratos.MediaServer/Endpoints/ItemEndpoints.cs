// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Stratos.Core.Access;
using Stratos.Core.Auth;
using Stratos.Core.ExternalRatings;
using Stratos.Core.Items;
using Stratos.Core.Items.Commands;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Texts;
using Stratos.Core.Watchlist.Commands;
using Stratos.Core.Music;
using Stratos.Core.People;
using Stratos.Core.Playback;
using Stratos.Core.ProfileRatings;
using Stratos.Core.Libraries;
using Stratos.Core.Scanning;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Scanning;
using Stratos.MediaServer.Security;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Progress;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps the item API (VID-05): <c>/api/v1/items</c> (a page of items, the newest, one item with its streams) and
/// <c>/api/v1/search</c>. Every query goes through the visibility filter, so an item of a library the profile may not see
/// is never listed, and its detail answers like a missing item (DECISIONS.md D-13).
/// </summary>
internal static partial class ItemEndpoints
{
    private const int DefaultLatest = 20;

    internal static readonly ItemKind[] LatestKinds = [ItemKind.Movie, ItemKind.Episode];

    private static readonly ItemKind[] _searchKinds = [ItemKind.Movie, ItemKind.Series, ItemKind.Episode, ItemKind.Person];

    /// <summary>Maps the item and search endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapItemEndpoints(this RouteGroupBuilder api)
    {
        var items = api.MapGroup("/items").WithTags("Items");

        items.MapGet("/", ListAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List items")
            .WithDescription(
                "Query: parentId (a library: its top-level items; an item: its children; none: the top-level items of every library the profile may see), "
                + "(parentId with a library's id is the library filter), recursive (true: everything below the parent), type (item kinds, comma separated: movie, series, season, episode), tag (a folder tag such as Korean: only items below a grouping folder of that name, any case), "
                + "isPlayed (true or false: the profile's played state), genre (comma separated, any one of them, any case), studio (comma separated, any one of them, any case), personId (a credited person), year, year.gte, year.lte (whole years), inWatchlist (true or false: the profile's list), "
                + "officialRating (comma-separated stored certification labels, any one of them, any case), artistId (a credited music artist), "
                + "providerId (comma-separated provider.identifier or provider=identifier pairs, any one of them), "
                + "nameStartsWith (literal folded sort-title prefix, # for names outside A–Z), nameLessThan (exclusive folded upper bound), "
                + "sort (title, dateAdded, year, releaseDate, indexNumber, lastPlayed, playCount, communityRating, duration, random; default title), order (asc or desc), page, pageSize (up to 100). Release date uses the premiere date or January 1 of the release year. Play count counts finished plays of the profile. A value that is not understood is a 400 naming the field.")
            .Produces<PagedResult<MediaItemSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        items.MapGet("/filters", FiltersAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List the values the filters offer")
            .WithDescription("The genres (with item counts), years (newest first) and official ratings present below a parent, for a filter sheet. Query: parentId (a library or an item the profile may see; a library the profile may not see is a 404; none: every library the profile may see), type (item kinds, comma separated; default movie, series).")
            .Produces<ItemFiltersDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapItemStudios();
        api.MapGet("/genres", ListGenresAsync)
            .WithTags("Items")
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List the genres of films and shows")
            .WithDescription("The genres of the items the profile may see, with item counts, by name (music has its own list under /music/genres). Query: libraryId (optional; a library the profile may not see is a 404), type (item kinds, comma separated: movie, series; default every kind).")
            .Produces<IReadOnlyList<ItemGenreDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        items.MapGet("/latest", LatestAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List the newest movies and episodes")
            .WithDescription("The recently added row. Query: libraryId (optional; a library the profile may not see is a 404), limit (1 to 100, default 20).")
            .Produces<IReadOnlyList<MediaItemSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        items.MapGet("/{id:guid}", GetAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("Get an item with its streams")
            .WithDescription("The detail of one item: container, size, streams, certification, and the profile's progress. An item the profile may not see is a 404.")
            .Produces<MediaItemDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        items.MapGet("/{id:guid}/ancestors", GetAncestorsAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("List an item's ancestors")
            .WithDescription("The visible parents, nearest first, then the library. A library itself has no ancestors. A missing or hidden target is a 404.")
            .Produces<IReadOnlyList<ItemAncestorDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        items.MapPut("/{id:guid}/rating", RateAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("Rate an item")
            .WithDescription("The profile's own star rating of the item: 0.5 to 5.0 in half steps, replacing an earlier one. Answers 204; stars off the scale are a 400, an item the profile may not see a 404.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);
        items.MapDelete("/{id:guid}/rating", RemoveRatingAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("Remove the rating of an item")
            .WithDescription("Removes the profile's own star rating of the item. Answers 204 also when there was none; an item the profile may not see is a 404.")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound);

        items.MapItemSimilar();
        items.MapItemSegments();

        items.MapPost("/{id:guid}/refresh", RefreshAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Refresh the metadata of an item")
            .WithDescription("Looks the item up again, metadata and images, whatever it has stored (GAPS #101); for a series or season also its seasons and episodes. Answers 202 and runs in the background as a scan of the item's library (progress as LibraryScanProgress over SignalR); when a scan of the library runs already, the item is picked up by the next one. 404 mediaItem.notFound.");

        api.MapGet("/search", SearchAsync)
            .WithTags("Items")
            .RequireAuthorization(AuthPolicies.Viewer)
            .WithSummary("Search titles and people")
            .WithDescription(
                "q matches titles or credited people, ignoring case. Query: q (required), type (comma-separated kinds, default movie, series, episode, person), "
                + "tag (restricts results to media items under a folder tag), page, pageSize (up to 100). Media items by title, then people by name.")
            .Produces<PagedResult<MediaItemSummaryDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized);
        return api;
    }

    private static async Task<IResult> ListGenresAsync(
        ClaimsPrincipal user,
        IContentAccessPolicy policy,
        IItemFacetQueries facets,
        CancellationToken cancellationToken,
        Guid? libraryId = null,
        string? type = null)
    {
        var errors = new Dictionary<string, string[]>();
        var kinds = ParseKinds(type, [], errors);
        if (errors.Count > 0)
        {
            return ProblemResult.Validation(errors);
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (libraryId is { } library && !await policy.CanSeeLibraryAsync(profileId, library, cancellationToken))
        {
            return ProblemResult.From(LibraryErrors.NotFound(library));
        }

        var genres = await facets.ListGenresAsync(profileId, libraryId, kinds, cancellationToken);
        return Results.Ok(genres.Select(genre => new ItemGenreDto(genre.Name, genre.ItemCount)).ToArray());
    }

    private static async Task<IResult> FiltersAsync(
        ClaimsPrincipal user,
        IContentAccessPolicy policy,
        IItemBrowseQueries queries,
        IItemFacetQueries facets,
        CancellationToken cancellationToken,
        Guid? parentId = null,
        string? type = null)
    {
        var errors = new Dictionary<string, string[]>();
        var kinds = ParseKinds(type, [ItemKind.Movie, ItemKind.Series], errors);
        if (errors.Count > 0)
        {
            return ProblemResult.Validation(errors);
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        // The parent is a library or an item; either one the profile may not see is a 404.
        if (parentId is { } parent
            && !await policy.CanSeeLibraryAsync(profileId, parent, cancellationToken)
            && await queries.GetAsync(parent, profileId, cancellationToken) is null)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(parent));
        }

        var filters = await facets.ListFiltersAsync(profileId, parentId, kinds, cancellationToken);
        return Results.Ok(new ItemFiltersDto([.. filters.Genres.Select(genre => new ItemGenreDto(genre.Name, genre.ItemCount))], [.. filters.Years], [.. filters.OfficialRatings]));
    }

    private static async Task<IResult> RefreshAsync(Guid id, RefreshItemHandler handler, LibraryScanCoordinator scans, CancellationToken cancellationToken)
    {
        var queued = await handler.HandleAsync(id, cancellationToken);
        if (queued.IsFailure)
        {
            return ProblemResult.From(queued.Error);
        }

        // A scan that runs already is not an error: the queued item waits for the next one.
        _ = scans.TryStart(new ScanRequest(queued.Value));
        return Results.Accepted();
    }

    private static async Task<IResult> ListAsync(
        ClaimsPrincipal user,
        IItemBrowseQueries queries,
        IItemImageStore images,
        IItemFacetQueries facets,
        WatchlistHandler watchlist,
        [FromServices] IMusicCatalogQueries? music,
        CancellationToken cancellationToken,
        Guid? parentId = null,
        bool recursive = false,
        string? type = null,
        string? sort = null,
        string? order = null,
        string? tag = null,
        string? isPlayed = null,
        string? genre = null,
        string? studio = null,
        Guid? personId = null,
        string? officialRating = null,
        Guid? artistId = null,
        string? providerId = null,
        string? year = null,
        [FromQuery(Name = "year.gte")] string? yearGte = null,
        [FromQuery(Name = "year.lte")] string? yearLte = null,
        string? inWatchlist = null,
        string? nameStartsWith = null,
        string? nameLessThan = null,
        int page = PageRequest.FirstPage,
        int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        var errors = new Dictionary<string, string[]>();
        CheckPage(request, errors);
        var kinds = ParseKinds(type, [], errors);
        var sortKey = ParseSort(sort, order, errors);
        var played = ParseBool(isPlayed, "isPlayed", errors);
        var listed = ParseBool(inWatchlist, "inWatchlist", errors);
        if (!BrowseNameFilter.IsValid(nameStartsWith))
        {
            errors["nameStartsWith"] = ["nameStartsWith must fit a sort title and contain no control characters."];
        }

        if (!BrowseNameFilter.IsValid(nameLessThan))
        {
            errors["nameLessThan"] = ["nameLessThan must fit a sort title and contain no control characters."];
        }

        var exactYear = ParseYear(year, "year", errors);
        var yearFrom = ParseYear(yearGte, "year.gte", errors);
        var yearTo = ParseYear(yearLte, "year.lte", errors);
        if (exactYear is not null && (yearFrom is not null || yearTo is not null))
        {
            errors["year"] = ["year cannot be combined with year.gte or year.lte."];
        }

        if (yearFrom > yearTo)
        {
            errors["year.gte"] = ["year.gte is after year.lte."];
        }

        var genres = (genre ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (genre is not null && genres.Length == 0)
        {
            errors["genre"] = ["genre needs at least one genre name."];
        }

        var studios = (studio ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (studio is not null && studios.Length == 0)
        {
            errors["studio"] = ["studio needs at least one studio name."];
        }

        var ratings = (officialRating ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (officialRating is not null && (ratings.Length == 0 || ratings.Any(rating => rating.Length > ContentRating.MaxCertificationLength || rating.Any(char.IsControl))))
        {
            errors["officialRating"] = ["officialRating needs certification labels of up to 32 characters without control characters."];
        }

        var providerIds = (providerId ?? string.Empty).Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(BrowseProviderId.Parse).ToArray();
        if (providerId is not null && (providerIds.Length == 0 || providerIds.Any(pair => pair is null)))
        {
            errors["providerId"] = ["providerId needs provider-qualified identifiers such as tmdb.123."];
        }

        if (artistId == Guid.Empty)
        {
            errors["artistId"] = ["artistId needs a music artist identifier."];
        }

        if (errors.Count > 0)
        {
            return ProblemResult.Validation(errors);
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        IReadOnlyList<Guid> artistItems = artistId is { } artist && music is not null
            ? await music.FindItemIdsByArtistsAsync(profileId, [artist], cancellationToken)
            : [];
        if (artistId is not null && artistItems.Count == 0)
        {
            return Results.Ok(PagedResult.Create<MediaItemSummaryDto>([], request, 0));
        }

        var result = await queries.QueryAsync(new BrowseQuery
        {
            ProfileId = profileId,
            ParentId = parentId,
            Recursive = recursive,
            Kinds = kinds,
            Ids = artistItems,
            Tag = tag,
            Played = played,
            Genres = genres,
            Studios = studios,
            PersonIds = personId is { } person ? [person] : [],
            OfficialRatings = ratings,
            ProviderIds = [.. providerIds.OfType<BrowseProviderId>()],
            YearFrom = exactYear ?? yearFrom,
            YearTo = exactYear ?? yearTo,
            InWatchlist = listed,
            NameFilter = new BrowseNameFilter(nameStartsWith, nameLessThan),
            Sort = [sortKey],
            StartIndex = (int)request.Offset,
            Limit = request.PageSize,
        }, cancellationToken);
        return Results.Ok(PagedResult.Create(await ToSummariesAsync(result.Items, images, cancellationToken, await WatchedAsync(watchlist, user, result.Items.Select(item => item.Id).ToArray(), cancellationToken), facets: facets, profileId: profileId), request, result.TotalCount));
    }

    private static async Task<IResult> LatestAsync(
        ClaimsPrincipal user,
        IContentAccessPolicy policy,
        IItemBrowseQueries queries,
        IItemImageStore images,
        IItemTextStore texts,
        IItemFacetQueries facets,
        WatchlistHandler watchlist,
        CancellationToken cancellationToken,
        Guid? libraryId = null,
        int limit = DefaultLatest)
    {
        if (limit is < 1 or > PageRequest.MaxPageSize)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["limit"] = [$"limit is 1 to {PageRequest.MaxPageSize}."] });
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (libraryId is { } library && !await policy.CanSeeLibraryAsync(profileId, library, cancellationToken))
        {
            return ProblemResult.From(LibraryErrors.NotFound(library));
        }

        var result = await queries.QueryAsync(
            new BrowseQuery
            {
                ProfileId = profileId,
                ParentId = libraryId,
                Recursive = true,
                Kinds = LatestKinds,
                Sort = [new BrowseSort(BrowseSortField.DateAdded, Descending: true)],
                Limit = limit,
            },
            cancellationToken);
        return Results.Ok(await ToSummariesAsync(result.Items, images, cancellationToken, await WatchedAsync(watchlist, user, result.Items.Select(item => item.Id).ToArray(), cancellationToken), texts, facets, profileId));
    }

    private static async Task<IResult> GetAsync(Guid id, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, IItemPeopleStore people, IItemTextStore texts, IExternalRatingStore ratings, IProfileRatingRepository profileRatings, WatchlistHandler watchlist, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (await queries.GetAsync(id, profileId, cancellationToken) is not { } item)
        {
            return ProblemResult.From(MediaItemErrors.NotFound(id));
        }

        var summary = (await ToSummariesAsync([item], images, cancellationToken, await WatchedAsync(watchlist, user, [item.Id], cancellationToken)))[0];
        var text = await texts.GetAsync(id, cancellationToken);
        var timeline = item.Kind == ItemKind.Movie ? await MovieTimeline.LoadAsync(queries, item, profileId, cancellationToken) : null;
        return Results.Ok(new MediaItemDetailDto
        {
            Id = summary.Id,
            LibraryId = summary.LibraryId,
            MediaType = summary.MediaType,
            Kind = summary.Kind,
            Title = summary.Title,
            DateAdded = summary.DateAdded,
            Images = summary.Images,
            ExternalIds = summary.ExternalIds,
            ParentId = summary.ParentId,
            Year = summary.Year,
            DurationMs = timeline is null ? summary.DurationMs : timeline.DurationMs,
            Parts = timeline is null ? [] : [.. timeline.Parts.Select(part => new MediaPartDto(part.Id, part.DurationMs))],
            SeriesId = summary.SeriesId,
            SeriesTitle = summary.SeriesTitle,
            Tags = summary.Tags,
            SeasonNumber = summary.SeasonNumber,
            EpisodeNumber = summary.EpisodeNumber,
            UserData = summary.UserData,
            OriginalTitle = text?.OriginalTitle,
            Overview = text?.Overview,
            Tagline = text?.Tagline,
            Genres = text?.Genres ?? [],
            CommunityRating = text?.CommunityRating,
            Certification = item.Certification,
            ChildCount = item.ChildCount,
            Container = item.Container,
            SizeBytes = item.SizeBytes,
            Streams = item.Streams,
            People = PeopleEndpoints.ToDtos(id, await people.ListAsync(id, cancellationToken)),
            ExternalRatings = [.. (await ratings.ListAsync(id, cancellationToken)).Select(rating => new ExternalRatingDto(ExternalRatingSources.ToText(rating.Source), rating.Value, rating.Scale, rating.VoteCount))],
            MyRating = await profileRatings.GetAsync(profileId, id, cancellationToken) is { } halves ? ProfileRatingStars.ToStars(halves) : null,
        });
    }

    private static async Task<IResult> SearchAsync(
        ClaimsPrincipal user,
        IItemBrowseQueries queries,
        IItemImageStore images,
        IItemFacetQueries facets,
        WatchlistHandler watchlist,
        IPersonStore people,
        CancellationToken cancellationToken,
        string? q = null,
        string? type = null,
        string? tag = null,
        int page = PageRequest.FirstPage,
        int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        var errors = new Dictionary<string, string[]>();
        CheckPage(request, errors);
        var kinds = ParseKinds(type, _searchKinds, errors);
        if (string.IsNullOrWhiteSpace(q))
        {
            errors["q"] = ["q is required: a part of a title."];
        }

        if (errors.Count > 0)
        {
            return ProblemResult.Validation(errors);
        }

        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var wantsPeople = kinds.Contains(ItemKind.Person);
        var mediaKinds = kinds.Where(kind => kind != ItemKind.Person).ToArray();
        var offset = (int)request.Offset;
        var media = wantsPeople && mediaKinds.Length == 0
            ? new BrowsePage([], 0)
            : await queries.QueryAsync(new BrowseQuery
            {
                ProfileId = profileId,
                Recursive = true,
                Kinds = mediaKinds,
                SearchTerm = q,
                SearchCreditNames = wantsPeople,
                Tag = tag,
                Sort = [new BrowseSort(BrowseSortField.Title)],
                StartIndex = offset,
                Limit = request.PageSize,
            }, cancellationToken);
        var summaries = await ToSummariesAsync(media.Items, images, cancellationToken,
            await WatchedAsync(watchlist, user, media.Items.Select(item => item.Id).ToArray(), cancellationToken),
            facets: facets, profileId: profileId);

        if (!wantsPeople || !string.IsNullOrWhiteSpace(tag))
        {
            return Results.Ok(PagedResult.Create(summaries, request, media.TotalCount));
        }

        var personOffset = Math.Max(0, offset - media.TotalCount);
        var (matches, total) = await people.SearchAsync(profileId, q, personOffset, request.PageSize - summaries.Count,
            cancellationToken: cancellationToken);
        return Results.Ok(PagedResult.Create<MediaItemSummaryDto>([.. summaries, .. matches.Select(PersonSummary)], request,
            checked(media.TotalCount + total)));
    }

    private static void CheckPage(PageRequest request, Dictionary<string, string[]> errors)
    {
        if (!request.IsValid)
        {
            errors["page"] = [$"page is 1 or more and pageSize 1 to {PageRequest.MaxPageSize}."];
        }
    }

    private static bool? ParseBool(string? value, string name, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (bool.TryParse(value.Trim(), out var parsed))
        {
            return parsed;
        }

        errors[name] = [$"{name} is true or false."];
        return null;
    }

    private static int? ParseYear(string? value, string name, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (int.TryParse(value.Trim(), System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var parsed) && parsed is >= 1 and <= 9999)
        {
            return parsed;
        }

        errors[name] = [$"{name} is a whole year such as 1999."];
        return null;
    }

    /// <summary>Parses comma-separated item kinds and records an error for an invalid kind.</summary>
    /// <param name="type">The requested item kinds.</param>
    /// <param name="fallback">The kinds when no filter is supplied.</param>
    /// <param name="errors">The validation errors.</param>
    /// <returns>The requested kinds or the fallback.</returns>
    internal static ItemKind[] ParseKinds(string? type, ItemKind[] fallback, Dictionary<string, string[]> errors)
    {
        if (string.IsNullOrWhiteSpace(type))
        {
            return fallback;
        }

        var kinds = new List<ItemKind>();
        foreach (var part in type.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            // Kind keys are camelCase on the wire ("movie", "episode"); clients may write them in any case.
            if (!ItemKind.TryCreate(char.ToLowerInvariant(part[0]) + part[1..], out var kind) || kind == ItemKind.Unknown)
            {
                errors["type"] = [$"'{part}' is not an item kind."];
                return fallback;
            }

            kinds.Add(kind);
        }

        return [.. kinds];
    }

    private static BrowseSort ParseSort(string? sort, string? order, Dictionary<string, string[]> errors)
    {
        var field = (sort?.Trim().ToLowerInvariant()) switch
        {
            null or "" or "title" => BrowseSortField.Title,
            "dateadded" => BrowseSortField.DateAdded,
            "year" => BrowseSortField.Year,
            "releasedate" => BrowseSortField.ReleaseDate,
            "indexnumber" => BrowseSortField.IndexNumber,
            "lastplayed" => BrowseSortField.LastPlayed,
            "playcount" => BrowseSortField.PlayCount,
            "communityrating" => BrowseSortField.CommunityRating,
            "duration" => BrowseSortField.Duration,
            "random" => BrowseSortField.Random,
            _ => (BrowseSortField?)null,
        };
        if (field is null)
        {
            errors["sort"] = ["sort is title, dateAdded, year, releaseDate, indexNumber, lastPlayed, playCount, communityRating, duration, or random."];
        }

        var descending = false;
        switch (order?.Trim().ToLowerInvariant())
        {
            case null or "" or "asc":
                break;
            case "desc":
                descending = true;
                break;
            default:
                errors["order"] = ["order is asc or desc."];
                break;
        }

        return new BrowseSort(field ?? BrowseSortField.Title, descending);
    }

    /// <summary>Maps browse items to summaries; an item on the watched set carries <c>userData.inWatchlist</c> (PROG-06).</summary>
    /// <param name="items">The items.</param>
    /// <param name="images">The image store.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <param name="watched">The items on the asking profile's list, or <c>null</c> when that is not asked.</param>
    /// <param name="texts">When set, the page's overviews are read with one query and carried on the summaries (CAPI-11); <c>null</c> leaves them out.</param>
    /// <param name="facets">When set (with <paramref name="profileId"/>), the page's genres, studio and official rating are read with three queries and carried on the summaries (CAPI-16); <c>null</c> leaves them out.</param>
    /// <param name="profileId">The asking profile, whose country picks the official rating.</param>
    /// <returns>The summaries, in the same order.</returns>
    internal static async Task<IReadOnlyList<MediaItemSummaryDto>> ToSummariesAsync(IReadOnlyList<BrowseItem> items, IItemImageStore images, CancellationToken cancellationToken, IReadOnlySet<Guid>? watched = null, IItemTextStore? texts = null, IItemFacetQueries? facets = null, Guid? profileId = null)
    {
        var all = items.Count == 0 ? [] : await images.ListAsync(items.Select(item => item.Id).ToArray(), cancellationToken);
        var byItem = all.GroupBy(image => image.ItemId).ToDictionary(group => group.Key, group => group.Select(ImageEndpoints.ToDto).ToArray());
        // One query for the page, not one per item (CAPI-11): only the callers that pass the store (Home rows) carry the overview.
        var overviews = texts is null || items.Count == 0 ? null : await texts.ListAsync([.. items.Select(item => item.Id)], cancellationToken);
        var facetsById = facets is null || profileId is null || items.Count == 0 ? null : await facets.GetFacetsAsync(profileId.Value, [.. items.Select(item => item.Id)], cancellationToken);
        var summaries = items.Select(item =>
        {
            var facet = facetsById?.GetValueOrDefault(item.Id);
            return ToSummary(item, ImageEndpoints.WithPlaceholder(item.Id, item.Kind, byItem.GetValueOrDefault(item.Id) ?? [])) with
            {
                Overview = overviews?.GetValueOrDefault(item.Id)?.Overview,
                Genres = facet is { Genres.Count: > 0 } ? facet.Genres : null,
                Studio = facet?.Studio,
                OfficialRating = facet?.OfficialRating,
            };
        }).ToArray();
        if (watched is null || watched.Count == 0)
        {
            return summaries;
        }

        return [.. summaries.Select(summary => watched.Contains(summary.Id)
            ? summary with { UserData = (summary.UserData ?? new UserItemDataDto(0, false)) with { InWatchlist = true } }
            : summary)];
    }

    /// <summary>Gets which of the items are on the asking profile's list (PROG-06); none when there is no profile.</summary>
    /// <param name="watchlist">The watchlist handler.</param>
    /// <param name="user">The caller.</param>
    /// <param name="ids">The items.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The items on the list.</returns>
    internal static async Task<IReadOnlySet<Guid>> WatchedAsync(WatchlistHandler watchlist, ClaimsPrincipal user, Guid[] ids, CancellationToken cancellationToken)
    {
        if (ids.Length == 0 || !TryReadProfile(user, out var profileId))
        {
            return new HashSet<Guid>();
        }

        return await watchlist.ContainsAsync(profileId, ids, cancellationToken).ConfigureAwait(false);
    }

    private static MediaItemSummaryDto ToSummary(BrowseItem item, ImageInfoDto[] images)
    {
        var isEpisode = item.Kind == ItemKind.Episode;
        return new MediaItemSummaryDto
        {
            Id = item.Id,
            LibraryId = item.LibraryId,
            MediaType = item.MediaType,
            Kind = item.Kind,
            Title = item.Title,
            DateAdded = item.DateAdded,
            Images = images,
            ExternalIds = new ExternalIdsDto(item.ExternalIds),
            ParentId = item.ParentId,
            Year = item.Year,
            DurationMs = item.DurationMs,
            SeriesId = item.SeriesId,
            SeriesTitle = item.SeriesTitle,
            Tags = item.Tags.Count > 0 ? item.Tags : null,
            SeasonNumber = isEpisode ? item.ParentIndexNumber : null,
            EpisodeNumber = isEpisode ? item.IndexNumber : null,
            UserData = item.UserPositionMs is { } position || item.UserIsPlayed
                ? new UserItemDataDto(item.UserPositionMs ?? 0, item.UserIsPlayed, item.UserLastPlayedAt)
                : null,
        };
    }

    private static async Task<IResult> RateAsync(Guid id, ItemRatingRequest request, ClaimsPrincipal user, SetProfileRatingHandler ratings, CancellationToken cancellationToken) =>
        TryReadProfile(user, out var profileId)
            ? (await ratings.SetAsync(profileId, id, request.Stars, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static async Task<IResult> RemoveRatingAsync(Guid id, ClaimsPrincipal user, SetProfileRatingHandler ratings, CancellationToken cancellationToken) =>
        TryReadProfile(user, out var profileId)
            ? (await ratings.RemoveAsync(profileId, id, cancellationToken)).ToHttpResult()
            : ProblemResult.From(AuthErrors.InvalidToken);

    private static MediaItemSummaryDto PersonSummary(PersonSearchHit person) => new()
    {
        Id = person.Id,
        Kind = ItemKind.Person,
        Title = person.Name,
        LibraryId = person.LibraryId,
        MediaType = person.MediaType,
        DateAdded = person.DateAdded,
        Images = person.HasPortrait
            ? [new ImageInfoDto(ImageType.Primary, PeopleEndpoints.PortraitPath(person.ItemId, person.Ordinal), string.Empty, 0, 0)]
            : [],
    };

    private static bool TryReadProfile(ClaimsPrincipal user, out Guid profileId) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId);
}
