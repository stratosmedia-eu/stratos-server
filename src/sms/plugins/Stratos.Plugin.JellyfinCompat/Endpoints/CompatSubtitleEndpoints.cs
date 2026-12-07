// SPDX-License-Identifier: GPL-3.0-only
// Copyright (c) Jellyfin Contributors.
// Copyright (c) Stratos Contributors. Modified: GetSubtitle and GetSubtitleWithTicks, delivery through ISubtitleService (cached WebVTT/SubRip/ASS), no timestamp shifting, JSON form (js) from WebVTT (CAPI-22), no picture formats, 2026-10-17.
// Derived from: jellyfin/Jellyfin.Api/Controllers/SubtitleController.cs @ 83d0d0e

using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Stratos.Core.Items.Queries;
using Stratos.Core.Storage;
using Stratos.Core.Subtitles;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Sdk;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// The subtitle files the apps fetch from the <c>DeliveryUrl</c> of a stream (JFC-04.3):
/// <c>/Videos/{id}/{mediaSourceId}/Subtitles/{index}/Stream.{format}</c> and the same with the start position in ticks.
/// </summary>
/// <remarks>
/// <para>
/// The file is the whole track with its own timestamps in WebVTT (<c>vtt</c>), SubRip (<c>srt</c>, <c>subrip</c>) or ASS
/// (<c>ass</c>, <c>ssa</c>). The start position is accepted and ignored: Stratos transcodes to HLS, which keeps the timeline of the
/// video, so a track never has to be shifted (Jellyfin does that for a transcode that starts in the middle). <c>addVttTimeMap</c> adds
/// the <c>X-TIMESTAMP-MAP</c> line HLS players need. The JSON form (<c>js</c>, CAPI-22) is made from the WebVTT track
/// (<c>CompatSubtitleTrackEvents</c>): <c>TrackEvents</c> in ticks; with a start position, cues that end before it are left out
/// (times are not shifted). Not delivered, answered 404: picture formats (they are burned in or drawn by the app), and
/// <c>subtitles.m3u8</c> (an HLS rendition of the track).
/// </para>
/// <para>The item must be visible to the profile (the same filter as the item itself); the media source id must be the item's.</para>
/// </remarks>
internal static class CompatSubtitleEndpoints
{
    private const string TimeMap = "WEBVTT\nX-TIMESTAMP-MAP=MPEGTS:900000,LOCAL:00:00:00.000";

    public static void Map(RouteGroupBuilder compat)
    {
        var group = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);
        group.MapGet("/Videos/{itemId:guid}/{mediaSourceId}/Subtitles/{index:int}/Stream.{format}", (
            Guid itemId, string mediaSourceId, int index, string format, ClaimsPrincipal user, [FromQuery] bool? addVttTimeMap,
            [FromServices] IItemBrowseQueries queries, [FromServices] ISubtitleService subtitles, CancellationToken cancellationToken) =>
            GetAsync(itemId, mediaSourceId, index, format, 0, addVttTimeMap == true, user, queries, subtitles, cancellationToken));
        group.MapGet("/Videos/{itemId:guid}/{mediaSourceId}/Subtitles/{index:int}/{startPositionTicks:long}/Stream.{format}", (
            Guid itemId, string mediaSourceId, int index, long startPositionTicks, string format, ClaimsPrincipal user, [FromQuery] bool? addVttTimeMap,
            [FromServices] IItemBrowseQueries queries, [FromServices] ISubtitleService subtitles, CancellationToken cancellationToken) =>
            GetAsync(itemId, mediaSourceId, index, format, startPositionTicks, addVttTimeMap == true, user, queries, subtitles, cancellationToken));
    }

    private static async Task<IResult> GetAsync(
        Guid itemId,
        string mediaSourceId,
        int index,
        string format,
        long startPositionTicks,
        bool addVttTimeMap,
        ClaimsPrincipal user,
        IItemBrowseQueries queries,
        ISubtitleService subtitles,
        CancellationToken cancellationToken)
    {
        var json = string.Equals(format, "js", StringComparison.OrdinalIgnoreCase);
        var wanted = SubtitleFormat.WebVtt;
        if ((!json && !SubtitleFormats.TryParse(format, out wanted))
            || !Guid.TryParse(mediaSourceId, out var source) || source != itemId
            || await queries.GetAsync(itemId, Guid.Parse(user.FindFirstValue(CompatClaims.Profile)!, CultureInfo.InvariantCulture), cancellationToken) is not { Kind: var kind }
            || (kind != ItemKind.Movie && kind != ItemKind.Episode))
        {
            return Results.NotFound();
        }

        var result = await subtitles.GetAsync(itemId, index, wanted, cancellationToken);
        if (result.IsFailure)
        {
            return StorageErrors.IsOffline(result.Error)
                ? Results.StatusCode(StatusCodes.Status503ServiceUnavailable)
                : result.Error.Code == SubtitleErrors.ConversionFailed.Code ? Results.StatusCode(StatusCodes.Status500InternalServerError) : Results.NotFound();
        }

        if (json)
        {
            return Results.Bytes(CompatSubtitleTrackEvents.Convert(Encoding.UTF8.GetString(result.Value.Content), startPositionTicks), "application/json");
        }

        var content = result.Value.Content;
        if (addVttTimeMap && wanted == SubtitleFormat.WebVtt)
        {
            content = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(content).Replace("WEBVTT", TimeMap, StringComparison.Ordinal));
        }

        return Results.File(content, SubtitleFormats.ContentType(wanted));
    }
}
