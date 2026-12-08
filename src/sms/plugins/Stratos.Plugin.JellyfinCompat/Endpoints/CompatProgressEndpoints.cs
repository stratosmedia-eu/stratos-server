// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Texts;
using Stratos.Core.Playback;
using Stratos.Core.ProfileRatings;
using Stratos.Core.Server;
using Stratos.Core.Trickplay;
using Stratos.Core.Watchlist.Commands;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Sdk;
using Stratos.Sdk.Progress;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// Progress and the rows of the Jellyfin apps' home screen (JFC-05): the playback reports (<c>/Sessions/Playing*</c>), the
/// played marks, <c>Resume</c> and <c>NextUp</c>. Everything ends in the same handlers and queries as the native API (PROG-01,
/// PROG-02), so a film stopped on the TV resumes on any other client at the same position.
/// </summary>
/// <remarks>
/// <para>
/// A report is read from the JSON body by hand: Jellyfin writes identifiers without dashes, and the apps send more members
/// than Stratos uses. Positions are ticks of 100 ns (10,000 per millisecond). The final report of a playback
/// (<c>Stopped</c>) is stored at once; a failed playback (<c>Failed: true</c>) changes nothing, because its position is not
/// where the person stopped.
/// </para>
/// <para>
/// Favourites (GAPS #92) use the native profile watchlist; the four favourite routes mark and unmark, and answer
/// with the item's user data like the played marks do.
/// </para>
/// </remarks>
internal static class CompatProgressEndpoints
{
    private const int TicksPerMillisecond = 10_000;
    private const double LikeStars = 5.0;
    private const double DislikeStars = 1.0;
    private const int DefaultNextUpLimit = 100;

    /// <summary>Maps the routes below the compat group.</summary>
    /// <param name="compat">The group of the compat routes.</param>
    public static void Map(RouteGroupBuilder compat)
    {
        var group = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);

        group.MapPost("/Sessions/Playing", (HttpRequest request, ClaimsPrincipal user, [FromServices] ReportProgressHandler progress, [FromServices] IItemBrowseQueries queries, CancellationToken ct) =>
            ReportAsync(request, user, progress, queries, isPaused: false, final: false, ct));
        group.MapPost("/Sessions/Playing/Progress", (HttpRequest request, ClaimsPrincipal user, [FromServices] ReportProgressHandler progress, [FromServices] IItemBrowseQueries queries, CancellationToken ct) =>
            ReportAsync(request, user, progress, queries, isPaused: null, final: false, ct));
        group.MapPost("/Sessions/Playing/Stopped", (HttpRequest request, ClaimsPrincipal user, [FromServices] ReportProgressHandler progress, [FromServices] IItemBrowseQueries queries, CancellationToken ct) =>
            ReportAsync(request, user, progress, queries, isPaused: true, final: true, ct));
        group.MapPost("/Sessions/Playing/Ping", () => Results.NoContent());

        // Played marks answer with the item's user data, as Jellyfin does. The userId in the path is the caller's own or nothing.
        group.MapPost("/Users/{userId:guid}/PlayedItems/{itemId:guid}", (Guid userId, Guid itemId, ClaimsPrincipal user, [FromServices] SetPlayedHandler played, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            IsOwn(userId, user) ? MarkAsync(itemId, user, played, queries, server, markPlayed: true, ct) : Task.FromResult(Results.NotFound()));
        group.MapDelete("/Users/{userId:guid}/PlayedItems/{itemId:guid}", (Guid userId, Guid itemId, ClaimsPrincipal user, [FromServices] SetPlayedHandler played, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            IsOwn(userId, user) ? MarkAsync(itemId, user, played, queries, server, markPlayed: false, ct) : Task.FromResult(Results.NotFound()));
        group.MapPost("/UserPlayedItems/{itemId:guid}", (Guid itemId, ClaimsPrincipal user, [FromServices] SetPlayedHandler played, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            MarkAsync(itemId, user, played, queries, server, markPlayed: true, ct));
        group.MapDelete("/UserPlayedItems/{itemId:guid}", (Guid itemId, ClaimsPrincipal user, [FromServices] SetPlayedHandler played, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            MarkAsync(itemId, user, played, queries, server, markPlayed: false, ct));

        // Favourites answer with the item's user data too. Per profile (GAPS #92); the userId in the path is the caller's own or nothing.
        group.MapPost("/UserFavoriteItems/{itemId:guid}", (Guid itemId, ClaimsPrincipal user, [FromServices] WatchlistHandler watchlist, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            FavoriteAsync(itemId, user, watchlist, queries, server, favorite: true, ct));
        group.MapDelete("/UserFavoriteItems/{itemId:guid}", (Guid itemId, ClaimsPrincipal user, [FromServices] WatchlistHandler watchlist, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            FavoriteAsync(itemId, user, watchlist, queries, server, favorite: false, ct));
        group.MapPost("/Users/{userId:guid}/FavoriteItems/{itemId:guid}", (Guid userId, Guid itemId, ClaimsPrincipal user, [FromServices] WatchlistHandler watchlist, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            IsOwn(userId, user) ? FavoriteAsync(itemId, user, watchlist, queries, server, favorite: true, ct) : Task.FromResult(Results.NotFound()));
        group.MapDelete("/Users/{userId:guid}/FavoriteItems/{itemId:guid}", (Guid userId, Guid itemId, ClaimsPrincipal user, [FromServices] WatchlistHandler watchlist, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            IsOwn(userId, user) ? FavoriteAsync(itemId, user, watchlist, queries, server, favorite: false, ct) : Task.FromResult(Results.NotFound()));

        // User data of one item and the rating (CAPI-13). Both answer with the item's user data. Jellyfin has no "hide from Resume"
        // route (the fork calls the native PUT/DELETE /api/v1/accounts/me/continue/{id}/hidden), so none is mapped here.
        group.MapGet("/UserItems/{itemId:guid}/UserData", GetUserDataAsync);
        group.MapGet("/Users/{userId:guid}/Items/{itemId:guid}/UserData", GetUserDataAsync);
        group.MapPost("/UserItems/{itemId:guid}/UserData", UpdateUserDataAsync);
        group.MapPost("/Users/{userId:guid}/Items/{itemId:guid}/UserData", UpdateUserDataAsync);
        group.MapPost("/UserItems/{itemId:guid}/Rating", (Guid itemId, bool? likes, ClaimsPrincipal user, [FromServices] SetProfileRatingHandler ratings, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            RateAsync(itemId, likes, user, ratings, queries, server, ct));
        group.MapDelete("/UserItems/{itemId:guid}/Rating", (Guid itemId, ClaimsPrincipal user, [FromServices] SetProfileRatingHandler ratings, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            RateAsync(itemId, null, user, ratings, queries, server, ct));
        group.MapPost("/Users/{userId:guid}/Items/{itemId:guid}/Rating", (Guid userId, Guid itemId, bool? likes, ClaimsPrincipal user, [FromServices] SetProfileRatingHandler ratings, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            IsOwn(userId, user) ? RateAsync(itemId, likes, user, ratings, queries, server, ct) : Task.FromResult(Results.NotFound()));
        group.MapDelete("/Users/{userId:guid}/Items/{itemId:guid}/Rating", (Guid userId, Guid itemId, ClaimsPrincipal user, [FromServices] SetProfileRatingHandler ratings, [FromServices] IItemBrowseQueries queries, [FromServices] IServerDescription server, CancellationToken ct) =>
            IsOwn(userId, user) ? RateAsync(itemId, null, user, ratings, queries, server, ct) : Task.FromResult(Results.NotFound()));

        group.MapGet("/UserItems/Resume", (HttpRequest request, ClaimsPrincipal user, [FromServices] IItemBrowseQueries queries, [FromServices] IItemImageStore images, [FromServices] IItemTextStore texts, [FromServices] IServerDescription server, [FromServices] ITrickplayReader trickplay, CancellationToken ct) =>
            ResumeAsync(request, user, queries, images, texts, server, trickplay, ct));
        group.MapGet("/Users/{userId:guid}/Items/Resume", (Guid userId, HttpRequest request, ClaimsPrincipal user, [FromServices] IItemBrowseQueries queries, [FromServices] IItemImageStore images, [FromServices] IItemTextStore texts, [FromServices] IServerDescription server, [FromServices] ITrickplayReader trickplay, CancellationToken ct) =>
            IsOwn(userId, user) ? ResumeAsync(request, user, queries, images, texts, server, trickplay, ct) : Task.FromResult(Results.NotFound()));
        group.MapGet("/Shows/NextUp", NextUpAsync);
    }

    private static Task<IResult> GetUserDataAsync(
        Guid itemId,
        Guid? userId,
        ClaimsPrincipal user,
        [FromServices] IItemBrowseQueries queries,
        [FromServices] IServerDescription server,
        CancellationToken cancellationToken) =>
        userId is { } requestedProfile && !IsOwn(requestedProfile, user)
            ? Task.FromResult(Results.NotFound())
            : UserDataAsync(itemId, user, queries, server, cancellationToken);

    private static async Task<IResult> UserDataAsync(
        Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, IServerDescription server, CancellationToken cancellationToken) =>
        await queries.GetAsync(itemId, Profile(user), cancellationToken) is { } item
            ? Results.Json(CompatBrowseEndpoints.Mapper(server).Map(item).UserData, CompatJson.Options)
            : Results.NotFound();

    private static async Task<IResult> UpdateUserDataAsync(
        Guid itemId,
        Guid? userId,
        JsonElement body,
        ClaimsPrincipal user,
        [FromServices] SetPlayedHandler played,
        [FromServices] SetProfileRatingHandler ratings,
        [FromServices] IItemBrowseQueries queries,
        [FromServices] IServerDescription server,
        [FromServices] WatchlistHandler watchlist,
        CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        if (userId is { } requestedProfile && requestedProfile != profile)
        {
            return Results.NotFound();
        }

        if (body.ValueKind != JsonValueKind.Object)
        {
            return Results.BadRequest();
        }

        long? positionTicks;
        bool? isPlayed;
        bool? isFavorite;
        bool? likes;
        double? rating;
        DateTimeOffset? lastPlayedAt;
        try
        {
            positionTicks = ReadUserDataValue<long>(body, "PlaybackPositionTicks");
            isPlayed = ReadUserDataValue<bool>(body, "Played");
            isFavorite = ReadUserDataValue<bool>(body, "IsFavorite");
            likes = ReadUserDataValue<bool>(body, "Likes");
            rating = ReadUserDataValue<double>(body, "Rating");
            lastPlayedAt = ReadUserDataValue<DateTimeOffset>(body, "LastPlayedDate");
        }
        catch (Exception exception) when (exception is JsonException or FormatException)
        {
            return Results.BadRequest();
        }

        if (positionTicks is < 0 || (rating is { } score && (!double.IsFinite(score) || score is < 0 or > 10)))
        {
            return Results.BadRequest();
        }

        // Apply the numeric score after Likes, as Jellyfin does. Native stores half-star steps.
        double? stars = likes is { } up ? up ? LikeStars : DislikeStars : null;
        if (rating is { } numeric)
        {
            stars = Math.Max(1, Math.Round(numeric, MidpointRounding.AwayFromZero)) / 2;
        }

        if ((positionTicks is not null || isPlayed is not null || lastPlayedAt is not null)
            && (await played.UpdateAsync(profile, itemId, positionTicks / TicksPerMillisecond, isPlayed, lastPlayedAt, cancellationToken)).IsFailure)
        {
            return Results.NotFound();
        }

        if (stars is { } value && (await ratings.SetAsync(profile, itemId, value, cancellationToken)).IsFailure)
        {
            return Results.NotFound();
        }

        if (isFavorite is { } favorite)
        {
            var result = favorite
                ? await watchlist.AddAsync(profile, itemId, cancellationToken)
                : await watchlist.RemoveAsync(profile, itemId, cancellationToken);
            if (result.IsFailure)
            {
                return Results.NotFound();
            }
        }

        return await UserDataAsync(itemId, user, queries, server, cancellationToken);
    }

    // likes: true is a thumbs up, false a thumbs down, absent (and DELETE) clears the rating.
    private static async Task<IResult> RateAsync(Guid itemId, bool? likes, ClaimsPrincipal user, SetProfileRatingHandler ratings, IItemBrowseQueries queries, IServerDescription server, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        var result = likes is { } up
            ? await ratings.SetAsync(profile, itemId, up ? LikeStars : DislikeStars, cancellationToken)
            : await ratings.RemoveAsync(profile, itemId, cancellationToken);
        return result.IsSuccess ? await UserDataAsync(itemId, user, queries, server, cancellationToken) : Results.NotFound();
    }

    private static async Task<IResult> FavoriteAsync(Guid itemId, ClaimsPrincipal user, WatchlistHandler watchlist, IItemBrowseQueries queries, IServerDescription server, bool favorite, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        var result = favorite
            ? await watchlist.AddAsync(profile, itemId, cancellationToken)
            : await watchlist.RemoveAsync(profile, itemId, cancellationToken);
        return result.IsSuccess ? await UserDataAsync(itemId, user, queries, server, cancellationToken) : Results.NotFound();
    }

    private static async Task<IResult> ReportAsync(HttpRequest request, ClaimsPrincipal user, ReportProgressHandler progress,
        IItemBrowseQueries queries, bool? isPaused, bool final, CancellationToken cancellationToken)
    {
        JsonElement body;
        try
        {
            using var document = await JsonDocument.ParseAsync(request.Body, cancellationToken: cancellationToken);
            body = document.RootElement.Clone();
        }
        catch (JsonException)
        {
            return Results.BadRequest();
        }

        if (body.ValueKind != JsonValueKind.Object || !TryReadId(body, out var itemId))
        {
            return Results.BadRequest();
        }

        // A playback that failed to start has no position worth keeping.
        if (final && ReadBool(body, "Failed") == true)
        {
            return Results.NoContent();
        }

        var profile = Profile(user);
        if (Find(body, "MediaSourceId") is { ValueKind: JsonValueKind.String } mediaSource
            && Guid.TryParse(mediaSource.GetString(), out var sourceId)
            && await CompatPlaybackEndpoints.FindPartAsync(queries, itemId, sourceId, profile, cancellationToken) is { } part)
        {
            itemId = part.Id;
        }

        var positionMs = (ReadLong(body, "PositionTicks") ?? 0) / TicksPerMillisecond;
        var report = new ProgressReport(itemId, positionMs, isPaused ?? ReadBool(body, "IsPaused") ?? false);
        var result = await progress.HandleAsync(profile, report, cancellationToken);
        return result.IsSuccess ? Results.NoContent() : Results.NotFound();
    }

    private static async Task<IResult> MarkAsync(Guid itemId, ClaimsPrincipal user, SetPlayedHandler played, IItemBrowseQueries queries, IServerDescription server, bool markPlayed, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        var result = markPlayed
            ? await played.MarkPlayedAsync(profile, itemId, cancellationToken)
            : await played.MarkUnplayedAsync(profile, itemId, cancellationToken);
        if (result.IsFailure || await queries.GetAsync(itemId, profile, cancellationToken) is not { } item)
        {
            return Results.NotFound();
        }

        return Results.Json(CompatBrowseEndpoints.Mapper(server).Map(item).UserData, CompatJson.Options);
    }

    private static async Task<IResult> ResumeAsync(HttpRequest request, ClaimsPrincipal user, IItemBrowseQueries queries, IItemImageStore images, IItemTextStore texts, IServerDescription server, ITrickplayReader trickplay, CancellationToken cancellationToken)
    {
        var parent = BrowseRequest.Guid(request.Query, "ParentId");
        var kinds = BrowseRequest.Kinds(request.Query, [ItemKind.Movie, ItemKind.Episode]);
        if (kinds is null || (request.Query.ContainsKey("ParentId") && parent is null))
        {
            return Results.Json(new QueryResult<BaseItemDto>([], 0, 0), CompatJson.Options);
        }

        // The most recently played first, whatever the app asks for: that is what the row means.
        var query = new BrowseQuery
        {
            ProfileId = Profile(user),
            ParentId = parent,
            Recursive = true,
            Kinds = kinds,
            Resumable = true,
            SearchTerm = request.Query["SearchTerm"].ToString() is { Length: > 0 } term ? term : null,
            Sort = [new(BrowseSortField.LastPlayed, Descending: true)],
        };
        return await CompatBrowseEndpoints.ListAsync(query, request.Query, queries, images, texts, server, trickplay, cancellationToken);
    }

    private static async Task<IResult> NextUpAsync(HttpRequest request, ClaimsPrincipal user, [FromServices] IItemBrowseQueries queries, [FromServices] IItemImageStore images, [FromServices] IItemTextStore texts, [FromServices] IServerDescription server, [FromServices] ITrickplayReader trickplay, CancellationToken cancellationToken)
    {
        var seriesId = BrowseRequest.Guid(request.Query, "SeriesId");
        var parentId = BrowseRequest.Guid(request.Query, "ParentId");
        var startIndex = BrowseRequest.Int(request.Query, "StartIndex") is > 0 and var start ? start : 0;
        if ((request.Query.ContainsKey("SeriesId") && seriesId is null) || (request.Query.ContainsKey("ParentId") && parentId is null))
        {
            return Results.Json(new QueryResult<BaseItemDto>([], 0, startIndex), CompatJson.Options);
        }

        // The query returns the next episode of every series; a series or a library narrows it afterwards.
        var narrowed = seriesId is not null || parentId is not null;
        var limit = BrowseRequest.Limit(request.Query, DefaultNextUpLimit) ?? DefaultNextUpLimit;
        var all = await queries.ListNextUpAsync(Profile(user), narrowed ? BrowseRequest.MaxLimit : Math.Min(BrowseRequest.MaxLimit, startIndex + limit), cancellationToken);
        var matching = all
            .Where(item => seriesId is null || item.SeriesId == seriesId)
            .Where(item => parentId is null || item.LibraryId == parentId || item.SeriesId == parentId)
            .ToArray();
        var page = matching.Skip(startIndex).Take(limit).ToArray();
        var mapper = CompatBrowseEndpoints.Mapper(server);
        var withSources = CompatBrowseEndpoints.WantsSources(request.Query);
        var pictures = await ItemImages.LoadAsync(images, page, cancellationToken);
        var stored = await CompatBrowseEndpoints.TextsAsync(texts, request.Query, page, always: false, cancellationToken);
        var items = page.Select(item => mapper.Map(item, withSources: withSources, images: pictures, texts: stored)).ToArray();
        await CompatTrickplayInfo.AddRequestedInfoAsync(items, request.Query, trickplay, cancellationToken);
        return Results.Json(new QueryResult<BaseItemDto>(items, matching.Length, startIndex), CompatJson.Options);
    }

    private static bool TryReadId(JsonElement body, out Guid id)
    {
        // ItemId, or the media source id, which is the item's id here.
        foreach (var name in new[] { "ItemId", "MediaSourceId" })
        {
            foreach (var property in body.EnumerateObject())
            {
                if (property.NameEquals(name) || string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
                {
                    if (property.Value.ValueKind == JsonValueKind.String && Guid.TryParse(property.Value.GetString(), out id))
                    {
                        return true;
                    }
                }
            }
        }

        id = Guid.Empty;
        return false;
    }

    private static long? ReadLong(JsonElement body, string name) =>
        Find(body, name) is { ValueKind: JsonValueKind.Number } value && value.TryGetInt64(out var number) ? number : null;

    private static T? ReadUserDataValue<T>(JsonElement body, string name) where T : struct =>
        Find(body, name)?.Deserialize<T?>(CompatJson.Options);

    private static bool? ReadBool(JsonElement body, string name) =>
        Find(body, name) is { ValueKind: JsonValueKind.True or JsonValueKind.False } value ? value.GetBoolean() : null;

    private static JsonElement? Find(JsonElement body, string name)
    {
        foreach (var property in body.EnumerateObject())
        {
            if (string.Equals(property.Name, name, StringComparison.OrdinalIgnoreCase))
            {
                return property.Value;
            }
        }

        return null;
    }

    private static bool IsOwn(Guid userId, ClaimsPrincipal user) => userId == Profile(user);

    private static Guid Profile(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(CompatClaims.Profile)!, CultureInfo.InvariantCulture);
}
