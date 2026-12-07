// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Stratos.Core.Access;
using Stratos.Core.Streaming.Decisions;
using Stratos.Core.Streaming.Sessions;
using Stratos.Plugin.JellyfinCompat.Auth;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// The HLS routes of the Jellyfin apps (JFC-04b), on Stratos' sessions (STR-03): <c>/Videos/{id}/master.m3u8</c> (the
/// <c>TranscodingUrl</c> of <c>PlaybackInfo</c>), <c>/Videos/{id}/main.m3u8</c>, the segments
/// <c>/Videos/{id}/hls1/{playlistId}/{segmentId}.{container}</c> (segment <c>-1</c> is the fMP4 initialization segment),
/// and <c>DELETE /Videos/ActiveEncodings</c>. Route shapes from Jellyfin's <c>DynamicHlsController</c> and
/// <c>HlsSegmentController</c> (JFC-R3), not their code.
/// </summary>
/// <remarks>
/// The session is named by <c>PlaySessionId</c> and must belong to the caller's sign-in and profile; the app's token
/// travels in the URIs as <c>api_key</c>, because a player fetching segments sends no header. Errors are empty answers,
/// as Jellyfin's are.
/// </remarks>
internal static class CompatHlsEndpoints
{
    private const string PlaylistContentType = "application/vnd.apple.mpegurl";
    private const string SegmentContentType = "video/mp4";
    private const string Variant = "main";

    /// <summary>Maps the routes below <paramref name="compat"/>.</summary>
    /// <param name="compat">The compat route group.</param>
    public static void Map(RouteGroupBuilder compat)
    {
        var hls = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);
        hls.MapMethods("/Videos/{itemId:guid}/master.m3u8", [HttpMethods.Get, HttpMethods.Head], MasterAsync);
        hls.MapGet("/Videos/{itemId:guid}/main.m3u8", MediaAsync);
        hls.MapGet("/Videos/{itemId:guid}/hls1/{playlistId}/{segmentId:int}.{container}", SegmentAsync);
        hls.MapDelete("/Videos/ActiveEncodings", StopAsync);
    }

    private static async Task<IResult> MasterAsync(Guid itemId, HttpRequest request, ClaimsPrincipal user, [FromServices] IPlaybackSessionFiles files, [FromServices] IContentAccessPolicy access, CancellationToken cancellationToken)
    {
        if (await FindAsync(itemId, request, user, files, access, cancellationToken) is not { } session)
        {
            return Results.NotFound();
        }

        request.HttpContext.Response.Headers.CacheControl = "no-store";
        var playlist = HlsPlaylistWriter.Master(session.Decision.MaxBitrate, session.Decision.Video == StreamAction.None, "main.m3u8" + Query(request, session));
        return Results.Text(playlist, PlaylistContentType);
    }

    private static async Task<IResult> MediaAsync(Guid itemId, HttpRequest request, ClaimsPrincipal user, [FromServices] IPlaybackSessionFiles files, [FromServices] IContentAccessPolicy access, CancellationToken cancellationToken)
    {
        if (await FindAsync(itemId, request, user, files, access, cancellationToken) is not { } session
            || await files.GetSegmentsAsync(session.Id, cancellationToken) is not { } segments)
        {
            return Results.NotFound();
        }

        var query = Query(request, session);
        request.HttpContext.Response.Headers.CacheControl = "no-store";
        var playlist = HlsPlaylistWriter.Media(
            segments,
            $"hls1/{Variant}/-1.mp4{query}",
            index => string.Create(CultureInfo.InvariantCulture, $"hls1/{Variant}/{index}.mp4{query}"));
        return Results.Text(playlist, PlaylistContentType);
    }

    private static async Task<IResult> SegmentAsync(
        Guid itemId,
        string playlistId,
        int segmentId,
        string container,
        HttpRequest request,
        ClaimsPrincipal user,
        [FromServices] IPlaybackSessionFiles files,
        [FromServices] IContentAccessPolicy access,
        CancellationToken cancellationToken)
    {
        if (!string.Equals(container, "mp4", StringComparison.OrdinalIgnoreCase)
            || segmentId < -1
            || await FindAsync(itemId, request, user, files, access, cancellationToken) is not { } session)
        {
            return Results.NotFound();
        }

        var file = segmentId == -1
            ? await files.GetInitAsync(session.Id, cancellationToken)
            : await files.GetSegmentAsync(session.Id, segmentId, cancellationToken);
        switch (file.State)
        {
            case PlaybackSessionFileState.Ready:
                return Results.File(file.Path!, SegmentContentType, enableRangeProcessing: true);
            case PlaybackSessionFileState.TimedOut:
                request.HttpContext.Response.Headers.RetryAfter = "2";
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            case PlaybackSessionFileState.Failed:
                return Results.StatusCode(StatusCodes.Status500InternalServerError);
            default:
                return Results.NotFound();
        }
    }

    /// <summary>Stops the caller's session named by <c>playSessionId</c>, or every session of the caller's sign-in without one.</summary>
    private static async Task<IResult> StopAsync(HttpRequest request, ClaimsPrincipal user, [FromServices] IPlaybackSessionFiles files, CancellationToken cancellationToken)
    {
        if (!Guid.TryParse(user.FindFirstValue(CompatClaims.SignIn), out var signInId))
        {
            return Results.NoContent();
        }

        var named = PlaySessionId(request);
        foreach (var session in files.ListForSignIn(signInId).Where(each => named is null || each.Id == named))
        {
            await files.StopAsync(session.Id, cancellationToken);
        }

        return Results.NoContent();
    }

    private static async Task<PlaybackSessionInfo?> FindAsync(
        Guid itemId,
        HttpRequest request,
        ClaimsPrincipal user,
        IPlaybackSessionFiles files,
        IContentAccessPolicy access,
        CancellationToken cancellationToken)
    {
        if (PlaySessionId(request) is not { } sessionId
            || files.Find(sessionId) is not { } session
            || session.ItemId != itemId
            || !Guid.TryParse(user.FindFirstValue(CompatClaims.Profile), out var profileId)
            || !Guid.TryParse(user.FindFirstValue(CompatClaims.SignIn), out var signInId)
            || session.ProfileId != profileId
            || session.SignInId != signInId)
        {
            return null;
        }

        // The visibility filter on every request (D-13): an item the profile may no longer see stops playing.
        return await access.CanSeeItemAsync(profileId, itemId, cancellationToken) ? session : null;
    }

    private static Guid? PlaySessionId(HttpRequest request) =>
        Guid.TryParse(request.Query["PlaySessionId"].ToString(), out var id) ? id : null;

    /// <summary>The query every URI in the playlists carries: the session, the source, and the app's token.</summary>
    private static string Query(HttpRequest request, PlaybackSessionInfo session)
    {
        var query = string.Create(CultureInfo.InvariantCulture, $"?MediaSourceId={session.ItemId:N}&PlaySessionId={session.Id:N}");
        return CompatCredentials.ReadToken(request) is { } token ? $"{query}&api_key={Uri.EscapeDataString(token)}" : query;
    }
}
