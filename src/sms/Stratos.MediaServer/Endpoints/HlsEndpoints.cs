// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Access;
using Stratos.Core.Auth;
using Stratos.Core.Items.Queries;
using Stratos.Core.Streaming;
using Stratos.Core.Streaming.Sessions;
using Stratos.Core.Subtitles;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.Status;
using Stratos.MediaServer.Streaming.Hls;
using Stratos.Sdk.Playback;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps the HLS sessions (STR-03, api-conventions "Streaming Endpoints"): the master and media playlists, the fMP4
/// initialization segment and the segments below <c>/api/v1/items/{id}/stream/</c>, and
/// <c>DELETE /api/v1/sessions/{id}</c>.
/// </summary>
/// <remarks>
/// Every file request carries <c>session</c> and the stream token (<c>token</c>) in the query, as the playlists write
/// them; the token must be for this item, and the session for the token's profile and sign-in. The visibility filter is
/// checked on every request (D-13). Tokens never reach the log (STR-01).
/// </remarks>
internal static class HlsEndpoints
{
    private const string SessionParameter = "session";
    private const string SegmentContentType = "video/mp4";

    /// <summary>Maps the endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapHlsEndpoints(this RouteGroupBuilder api)
    {
        var stream = api.MapGroup("/items/{id:guid}/stream").AllowAnonymous().WithTags("Playback");
        stream.MapGet("/master.m3u8", MasterAsync)
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: HlsSessionManager.PlaylistContentType)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Master playlist of a remux or transcode")
            .WithDescription("Opened from the stream URL that playback-info returns. Authenticated by the stream token and the session in the query.");
        stream.MapGet("/subtitles/{index:int}/main.m3u8", SubtitleMediaAsync)
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: HlsSessionManager.PlaylistContentType)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Media playlist of one WebVTT subtitle track");
        stream.MapGet("/{quality}/main.m3u8", MediaAsync)
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: HlsSessionManager.PlaylistContentType)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Media playlist of a remux or transcode");
        stream.MapGet("/{quality}/init.mp4", InitAsync)
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: SegmentContentType)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .Produces(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("Initialization segment (fMP4)");
        stream.MapGet("/{quality}/segment-{segment:int}.m4s", SegmentAsync)
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: SegmentContentType)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status500InternalServerError)
            .Produces(StatusCodes.Status503ServiceUnavailable)
            .WithSummary("One segment (fMP4)")
            .WithDescription("Waits while the server is still writing it; a segment far from what is being written starts the conversion again there (a seek). 503 with Retry-After when it is not ready in time.");

        api.MapDelete("/sessions/{id:guid}", StopAsync)
            .RequireAuthorization(AuthPolicies.Viewer)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithTags("Playback")
            .WithSummary("Stop a remux or transcode")
            .WithDescription("Ends the session of playback-info's sessionId and deletes its files. Only the device that started it can stop it; the server also stops sessions nobody asks for.");
        return api;
    }

    private static async Task<IResult> MasterAsync(Guid id, HttpContext context, HlsSessionManager sessions, IStreamTokens tokens, IContentAccessPolicy access, IMediaItemQueries items, CancellationToken cancellationToken)
    {
        var (session, token, failure) = await FindAsync(id, context, sessions, tokens, access, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        var detail = await items.GetDetailAsync(id, session!.ProfileId, cancellationToken);
        return Playlist(context, HlsPlaylists.Master(session, token!, detail?.Streams ?? []));
    }

    private static async Task<IResult> SubtitleMediaAsync(Guid id, int index, HttpContext context, HlsSessionManager sessions, IStreamTokens tokens, IContentAccessPolicy access, IMediaItemQueries items, CancellationToken cancellationToken)
    {
        var (session, token, failure) = await FindAsync(id, context, sessions, tokens, access, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        var detail = await items.GetDetailAsync(id, session!.ProfileId, cancellationToken);
        if (detail is null || !detail.Streams.Any(track => track.Kind == MediaStreamKind.Subtitle && track.Index == index && !track.NeedsBurnIn))
        {
            return ProblemResult.From(SubtitleErrors.NotFound(index));
        }

        return Playlist(context, HlsPlaylists.SubtitleMedia(token!, index, detail.DurationMs ?? 0));
    }

    private static async Task<IResult> MediaAsync(Guid id, string quality, HttpContext context, HlsSessionManager sessions, IStreamTokens tokens, IContentAccessPolicy access, CancellationToken cancellationToken)
    {
        var (session, token, failure) = await FindAsync(id, context, sessions, tokens, access, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        if (quality != HlsPlaylists.Variant)
        {
            return ProblemResult.From(PlaybackErrors.SessionNotFound);
        }

        return Playlist(context, await HlsPlaylists.MediaAsync(session!, token!, cancellationToken));
    }

    private static async Task<IResult> InitAsync(Guid id, string quality, HttpContext context, HlsSessionManager sessions, IStreamTokens tokens, IContentAccessPolicy access, BandwidthMeter meter, CancellationToken cancellationToken)
    {
        var (session, _, failure) = await FindAsync(id, context, sessions, tokens, access, cancellationToken);
        if (failure is not null || quality != HlsPlaylists.Variant)
        {
            return failure ?? ProblemResult.From(PlaybackErrors.SessionNotFound);
        }

        return File(context, await session!.GetInitAsync(cancellationToken), meter, session.Id);
    }

    private static async Task<IResult> SegmentAsync(Guid id, string quality, int segment, HttpContext context, HlsSessionManager sessions, IStreamTokens tokens, IContentAccessPolicy access, BandwidthMeter meter, CancellationToken cancellationToken)
    {
        var (session, _, failure) = await FindAsync(id, context, sessions, tokens, access, cancellationToken);
        if (failure is not null || quality != HlsPlaylists.Variant)
        {
            return failure ?? ProblemResult.From(PlaybackErrors.SessionNotFound);
        }

        return File(context, await session!.GetSegmentAsync(segment, cancellationToken), meter, session.Id);
    }

    private static async Task<IResult> StopAsync(Guid id, ClaimsPrincipal user, HlsSessionManager sessions, CancellationToken cancellationToken)
    {
        // Another device's session is answered like one that does not exist.
        if (!Guid.TryParse(user.FindFirstValue(StratosClaims.Session), out var signInId) || sessions.Find(id) is not { } session || session.SignInId != signInId)
        {
            return ProblemResult.From(PlaybackErrors.SessionNotFound);
        }

        await sessions.StopAsync(id, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<(HlsSession? Session, string? Token, IResult? Failure)> FindAsync(
        Guid itemId,
        HttpContext context,
        HlsSessionManager sessions,
        IStreamTokens tokens,
        IContentAccessPolicy access,
        CancellationToken cancellationToken)
    {
        var query = context.Request.Query;
        if (query[StreamEndpoints.TokenParameter] is not [{ Length: > 0 } token])
        {
            return (null, null, ProblemResult.From(AuthErrors.NotAuthenticated));
        }

        var grant = await tokens.ValidateAsync(token, itemId, cancellationToken);
        if (grant.IsFailure)
        {
            return (null, null, ProblemResult.From(grant.Error));
        }

        if (query[SessionParameter] is not [{ } text]
            || !Guid.TryParseExact(text, "N", out var sessionId)
            || sessions.Find(sessionId) is not { } session
            || session.ItemId != itemId
            || session.ProfileId != grant.Value.ProfileId
            || session.SignInId != grant.Value.SignInId)
        {
            return (null, null, ProblemResult.From(PlaybackErrors.SessionNotFound));
        }

        if (!await access.CanSeeItemAsync(grant.Value.ProfileId, itemId, cancellationToken))
        {
            return (null, null, ProblemResult.From(PlaybackErrors.SessionNotFound));
        }

        return (session, token, null);
    }

    private static IResult Playlist(HttpContext context, string text)
    {
        context.Response.Headers.CacheControl = "no-store";
        return Results.Text(text, HlsSessionManager.PlaylistContentType);
    }

    private static IResult File(HttpContext context, (PlaybackSessionFileState State, string? Path) file, BandwidthMeter meter, Guid sessionId)
    {
        switch (file.State)
        {
            case PlaybackSessionFileState.Ready:
                context.Response.Headers.CacheControl = "no-cache";
                var segment = new FileInfo(file.Path!);
                if (!segment.Exists)
                {
                    // The session cleanup removed the segment between the lookup and now: the usual "gone" answer.
                    return Results.NotFound();
                }

                meter.RecordSession(sessionId, segment.Length);
                return Results.File(file.Path!, SegmentContentType, enableRangeProcessing: true);
            case PlaybackSessionFileState.TimedOut:
                context.Response.Headers.RetryAfter = "2";
                return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
            case PlaybackSessionFileState.Failed:
                return ProblemResult.From(PlaybackErrors.TranscodeFailed);
            default:
                return Results.NotFound();
        }
    }
}
