// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Net;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Stratos.Core.Accounts.Queries;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Items.Queries;
using Stratos.Core.Playback;
using Stratos.Core.Server;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Discovery;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Sdk;
using Stratos.Sdk.Paging;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// The small routes the apps ask for beyond browsing (JFC-03c, from the owner's device logs): empty answers in Jellyfin's
/// shapes for what Stratos does not have (theme media, intros, extras, live TV, persons and artists),
/// similar items, media segments, a dropped client log, ancestors, static localization lists, and endpoint, session and user information.
/// </summary>
/// <remarks>
/// Every route needs the compat sign-in. A route about one item answers 404 for an unknown item and for an item of a library
/// the profile may not see (D-13). Nothing here shows another user's data: <c>/Sessions</c> is the caller's own session and
/// <c>/Users</c> lists accounts for server administrators only.
/// </remarks>
internal static partial class CompatExtrasEndpoints
{
    private const int UsersPageSize = PageRequest.MaxPageSize;

    private static readonly CultureDto[] _cultures =
    [
        new("English", "English", "en", ["eng"]),
        new("German", "German", "de", ["deu", "ger"]),
        new("Croatian", "Croatian", "hr", ["hrv"]),
        new("French", "French", "fr", ["fra", "fre"]),
        new("Spanish", "Spanish", "es", ["spa"]),
        new("Italian", "Italian", "it", ["ita"]),
        new("Japanese", "Japanese", "ja", ["jpn"]),
    ];

    private static readonly CountryInfo[] _countries =
    [
        new("US", "United States", "US", "USA"),
        new("GB", "United Kingdom", "GB", "GBR"),
        new("DE", "Germany", "DE", "DEU"),
        new("HR", "Croatia", "HR", "HRV"),
        new("FR", "France", "FR", "FRA"),
        new("JP", "Japan", "JP", "JPN"),
    ];

    private static readonly ParentalRating[] _ratings =
    [
        Rating("G", 1),
        Rating("PG", 5),
        Rating("PG-13", 7),
        Rating("R", 9),
        Rating("NC-17", 10),
    ];

    private static readonly LocalizationOption[] _options =
    [
        new("English (United States)", "en-US"),
        new("German", "de"),
        new("Croatian", "hr"),
    ];

    /// <summary>Maps the routes below the compat group.</summary>
    /// <param name="compat">The group of the compat routes.</param>
    public static void Map(RouteGroupBuilder compat)
    {
        var extras = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);
        var stub = new CompatRouteMetadata(CompatRouteStatus.Stub);

        // Things about one item that Stratos does not have yet: an empty answer for an item the profile can see, 404 otherwise.
        extras.MapGet("/Items/{itemId:guid}/ThemeMedia", ThemeMediaAsync).WithMetadata(stub);
        extras.MapGet("/Items/{itemId:guid}/Intros", (Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken ct) =>
            WhenVisibleAsync(itemId, user, queries, EmptyPage, ct)).WithMetadata(stub);
        extras.MapGet("/Items/{itemId:guid}/SpecialFeatures", (Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken ct) =>
            WhenVisibleAsync(itemId, user, queries, EmptyArray, ct)).WithMetadata(stub);
        extras.MapGet("/Items/{itemId:guid}/LocalTrailers", (Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken ct) =>
            WhenVisibleAsync(itemId, user, queries, EmptyArray, ct)).WithMetadata(stub);
        extras.MapGet("/Users/{userId:guid}/Items/{itemId:guid}/Intros", (Guid userId, Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken ct) =>
            IsOwn(userId, user) ? WhenVisibleAsync(itemId, user, queries, EmptyPage, ct) : Task.FromResult(Results.NotFound())).WithMetadata(stub);
        extras.MapGet("/Users/{userId:guid}/Items/{itemId:guid}/SpecialFeatures", (Guid userId, Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken ct) =>
            IsOwn(userId, user) ? WhenVisibleAsync(itemId, user, queries, EmptyArray, ct) : Task.FromResult(Results.NotFound())).WithMetadata(stub);
        extras.MapGet("/Users/{userId:guid}/Items/{itemId:guid}/LocalTrailers", (Guid userId, Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken ct) =>
            IsOwn(userId, user) ? WhenVisibleAsync(itemId, user, queries, EmptyArray, ct) : Task.FromResult(Results.NotFound())).WithMetadata(stub);
        MapSimilar(extras);

        extras.MapGet("/MediaSegments/{itemId:guid}", MediaSegmentsAsync);

        // Pages that stay empty until the metadata (VID-05.3) and music (MUS) arrive; Stratos has no live TV.
        extras.MapGet("/Artists", EmptyPage).WithMetadata(stub);
        extras.MapGet("/LiveTv/Channels", EmptyPage).WithMetadata(stub);
        extras.MapGet("/LiveTv/Programs", EmptyPage).WithMetadata(stub);

        // A client log may hold tokens: the body is not read, not stored, and not logged.
        extras.MapPost("/ClientLog/Document", () => Results.Json(new ClientLogDocumentResponseDto(string.Empty), CompatJson.Options)).WithMetadata(stub);

        extras.MapGet("/Items/{itemId:guid}/Ancestors", AncestorsAsync);
        extras.MapGet("/Videos/{itemId:guid}/AdditionalParts", AdditionalPartsAsync);

        extras.MapGet("/Localization/Cultures", () => Results.Json(_cultures, CompatJson.Options));
        extras.MapGet("/Localization/Countries", () => Results.Json(_countries, CompatJson.Options));
        extras.MapGet("/Localization/ParentalRatings", () => Results.Json(_ratings, CompatJson.Options));
        extras.MapGet("/Localization/Options", () => Results.Json(_options, CompatJson.Options));

        extras.MapGet("/System/Endpoint", GetEndpoint);
        extras.MapGet("/Sessions", GetSessionsAsync);
        extras.MapGet("/Users", GetUsersAsync);
    }

    /// <summary>Describes where a connection comes from, by its address and nothing else (never by a header a client can set).</summary>
    /// <param name="remote">The address of the peer, or <c>null</c> when the connection has none.</param>
    /// <returns>Local for loopback; in the network for loopback and the local networks discovery answers.</returns>
    internal static EndPointInfo Describe(IPAddress? remote) =>
        remote is null
            ? new EndPointInfo(false, false)
            : new EndPointInfo(IPAddress.IsLoopback(remote), IPAddress.IsLoopback(remote) || DiscoveryProtocol.IsLocalNetwork(remote));

    private static IResult GetEndpoint(HttpContext context) =>
        Results.Json(Describe(context.Connection.RemoteIpAddress), CompatJson.Options);

    private static async Task<IResult> ThemeMediaAsync(Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken cancellationToken) =>
        await WhenVisibleAsync(
            itemId,
            user,
            queries,
            () => Results.Json(new AllThemeMediaResult(ThemeMediaResult.Empty(itemId), ThemeMediaResult.Empty(itemId), ThemeMediaResult.Empty(itemId)), CompatJson.Options),
            cancellationToken);

    private static async Task<IResult> AdditionalPartsAsync(Guid itemId, HttpRequest request, ClaimsPrincipal user,
        IItemBrowseQueries queries, IServerDescription server, CancellationToken cancellationToken)
    {
        if (BrowseRequest.Guid(request.Query, "UserId") is { } requested && requested != Guid.Empty && !IsOwn(requested, user))
        {
            return Results.NotFound();
        }

        var profile = Profile(user);
        if (await queries.GetAsync(itemId, profile, cancellationToken) is not { } item)
        {
            return Results.NotFound();
        }

        var timeline = item.Kind == ItemKind.Movie ? await MovieTimeline.LoadAsync(queries, item, profile, cancellationToken) : null;
        var mapper = CompatBrowseEndpoints.Mapper(server);
        BaseItemDto[] parts = timeline is null
            ? []
            : [.. timeline.Parts.Skip(1).Select(part => mapper.Map(part))];
        return Results.Json(new QueryResult<BaseItemDto>(parts, parts.Length, 0), CompatJson.Options);
    }

    private static async Task<IResult> AncestorsAsync(Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, IServerDescription server, CancellationToken cancellationToken)
    {
        var ancestors = await ItemAncestorsQuery.GetAsync(queries, itemId, Profile(user), cancellationToken);
        if (ancestors is null)
        {
            return Results.NotFound();
        }

        var mapper = new BaseItemMapper(server.Id.ToString("N", CultureInfo.InvariantCulture));
        var items = ancestors.Parents.Select(mapper.MapAncestor).ToList();
        if (ancestors.Library is { } library)
        {
            items.Add(mapper.MapView(library));
        }

        return Results.Json(items, CompatJson.Options);
    }

    // The caller's own sign-in only: its id comes from the verified token, the device text from the caller's own headers.
    private static async Task<IResult> GetSessionsAsync(HttpRequest request, ClaimsPrincipal user, ISignInStore signIns, IServerDescription server, TimeProvider time, CancellationToken cancellationToken)
    {
        var device = CompatCredentials.ReadDevice(request);
        var deviceFilter = request.Query["deviceId"].ToString();
        if (!Guid.TryParse(user.FindFirstValue(CompatClaims.SignIn), out var signInId) || (deviceFilter.Length > 0 && deviceFilter != device.DeviceId))
        {
            return Results.Json(Array.Empty<SessionInfoDto>(), CompatJson.Options);
        }

        var signIn = await signIns.GetAsync(signInId, cancellationToken);
        var session = new SessionInfoDto(
            signInId.ToString("N", CultureInfo.InvariantCulture),
            Profile(user),
            user.FindFirstValue(CompatClaims.ProfileName) ?? string.Empty,
            device.Client ?? string.Empty,
            device.DeviceId ?? string.Empty,
            device.Name ?? string.Empty,
            device.ClientVersion ?? string.Empty,
            server.Id.ToString("N", CultureInfo.InvariantCulture),
            signIn?.LastUsedAt ?? time.GetUtcNow());
        return Results.Json(new[] { session }, CompatJson.Options);
    }

    // Server administrators on the home network (the administration port's rule, D-37) see every profile as a user; everyone
    // else, a server admin calling from outside included, sees only themselves (ADMNET-01g.1).
    private static async Task<IResult> GetUsersAsync(HttpContext context, ClaimsPrincipal user, IAccountQueries accounts, IServerDescription server, CancellationToken cancellationToken)
    {
        var serverId = server.Id.ToString("N", CultureInfo.InvariantCulture);
        if (!CompatAdminView.IsAllowed(context, user))
        {
            var own = new UserDto(user.FindFirstValue(CompatClaims.ProfileName) ?? string.Empty, serverId, server.Name, Profile(user), new UserConfiguration(), new UserPolicy());
            return Results.Json(new[] { own }, CompatJson.Options);
        }

        var users = new List<UserDto>();
        for (var page = PageRequest.FirstPage; ; page++)
        {
            var result = await accounts.ListAsync(new PageRequest(page, UsersPageSize), cancellationToken);
            users.AddRange(result.Items.SelectMany(account => account.Profiles).Select(profile =>
                new UserDto(profile.Name, serverId, server.Name, profile.Id, new UserConfiguration(), new UserPolicy { IsAdministrator = profile.Role == UserRole.ServerAdmin })));
            if (page >= result.TotalPages)
            {
                break;
            }
        }

        return Results.Json(users, CompatJson.Options);
    }

    // Runs the answer when the item (or a library view of that id) exists and is visible to the profile.
    private static async Task<IResult> WhenVisibleAsync(Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, Func<IResult> answer, CancellationToken cancellationToken)
    {
        var profile = Profile(user);
        var visible = await queries.GetAsync(itemId, profile, cancellationToken) is not null
            || (await queries.ListViewsAsync(profile, cancellationToken)).Any(view => view.Id == itemId);
        return visible ? answer() : Results.NotFound();
    }

    private static IResult EmptyPage() => Results.Json(new QueryResult<BaseItemDto>([], 0, 0), CompatJson.Options);

    private static IResult EmptyArray() => Results.Json(Array.Empty<BaseItemDto>(), CompatJson.Options);

    private static ParentalRating Rating(string name, int score) => new(name, score, new ParentalRatingScore(score, null));

    private static bool IsOwn(Guid userId, ClaimsPrincipal user) => userId == Profile(user);

    private static Guid Profile(ClaimsPrincipal user) => Guid.Parse(user.FindFirstValue(CompatClaims.Profile)!, CultureInfo.InvariantCulture);
}
