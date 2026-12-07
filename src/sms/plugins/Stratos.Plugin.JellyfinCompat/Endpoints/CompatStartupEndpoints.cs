// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// The small routes the apps call right after sign-in so that their home screen opens (JFC-03b): display preferences, the
/// continue-watching and next-up rows, genres, and the user's avatar. What each client sends and what happens when the
/// answer is missing was recorded in study JFC-R4.
/// </summary>
/// <remarks>
/// <c>/Sessions/Capabilities*</c> was mapped with the sign-in routes (JFC-02). <c>/Localization/*</c> came with JFC-03c
/// (<c>CompatExtrasEndpoints</c>): no client calls it on the way to the home screen, but jellyfin-web does.
/// <c>/socket</c> is not mapped: every client keeps browsing
/// when the WebSocket is refused (JFC-R4 section 3.7).
/// </remarks>
internal static class CompatStartupEndpoints
{
    private static readonly IReadOnlyDictionary<string, string?> _homeScreen = new Dictionary<string, string?>
    {
        ["skipBackLength"] = "10000",
        ["skipForwardLength"] = "30000",
        ["homesection0"] = "smalllibrarytiles",
        ["homesection1"] = "resume",
        ["homesection2"] = "nextup",
        ["homesection3"] = "latestmedia",
    };

    /// <summary>Maps the routes below the compat group.</summary>
    /// <param name="compat">The group of the compat routes.</param>
    public static void Map(RouteGroupBuilder compat)
    {
        var startup = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);

        // Display preferences are not stored yet: every id answers the same defaults and a save is accepted and dropped.
        startup.MapGet("/DisplayPreferences/{displayPreferencesId}", GetDisplayPreferences);
        startup.MapPost("/DisplayPreferences/{displayPreferencesId}", () => Results.NoContent());

        // Resume and NextUp are CompatProgressEndpoints (JFC-05).

        // Stratos has no user avatars: the apps draw the user's initial or a symbol when the answer is 404. Open without
        // sign-in like Jellyfin's own route (apps load it as a plain image URL), and it answers 404 to everyone, so it tells
        // nobody anything.
        compat.MapMethods("/Users/{userId:guid}/Images/{imageType}", [HttpMethods.Get, HttpMethods.Head], () => Results.NotFound());
    }

    private static IResult GetDisplayPreferences(string displayPreferencesId) =>
        Results.Json(new DisplayPreferencesDto(displayPreferencesId, _homeScreen) { ViewType = displayPreferencesId }, CompatJson.Options);

    private static bool IsOwn(Guid userId, ClaimsPrincipal user) =>
        Guid.TryParse(user.FindFirstValue(CompatClaims.Profile), out var profile) && profile == userId;
}
