// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using Stratos.Core.Items.Queries;
using Stratos.Core.Trickplay;
using Stratos.Plugin.JellyfinCompat.Auth;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Sdk.Items;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

/// <summary>
/// The scrub-preview routes (TRK-03): <c>/Videos/{itemId}/Trickplay/{width}/{index}.jpg</c> and the playlist
/// <c>/Videos/{itemId}/Trickplay/{width}/tiles.m3u8</c>, and the <c>Trickplay</c> info on the item (Jellyfin 10.9 and later).
/// </summary>
/// <remarks>
/// Stratos makes one resolution, so only its own thumbnail width (320) is answered; any other width is a 404. The tiles are JPEG,
/// as the Jellyfin apps expect, converted from the WebP sheets on first request (<see cref="ITrickplayReader"/>). The item must be
/// visible to the profile (D-13). Written from Jellyfin's route shapes and playlist format (DECISIONS.md D-04: facts, not copied controller code).
/// </remarks>
internal static class CompatTrickplayEndpoints
{
    public static void Map(RouteGroupBuilder compat)
    {
        var group = compat.MapGroup(string.Empty).RequireAuthorization(CompatAuthenticationHandler.Policy);
        group.MapGet("/Videos/{itemId:guid}/Trickplay", WidthInfoAsync);
        group.MapGet("/Videos/{itemId:guid}/Trickplay/{width:int}/tiles.m3u8", PlaylistAsync);
        group.MapGet("/Videos/{itemId:guid}/Trickplay/{width:int}/{index:int}.jpg", TileAsync);
    }

    private static async Task<IResult> WidthInfoAsync(
        Guid itemId, ClaimsPrincipal user, [FromServices] IItemBrowseQueries queries, [FromServices] ITrickplayReader reader, CancellationToken cancellationToken)
    {
        if (!await IsVisibleAsync(itemId, user, queries, cancellationToken))
        {
            return Results.NotFound();
        }

        return Results.Json(await CompatTrickplayInfo.ByWidthAsync(itemId, reader, cancellationToken), CompatJson.Options);
    }

    /// <summary>Writes the HLS image playlist of the tiles.</summary>
    /// <param name="layout">The layout of the sprites.</param>
    /// <param name="itemId">The item.</param>
    /// <param name="apiKey">The API key to put on the tile URLs, or <c>null</c> to leave it out.</param>
    /// <returns>The playlist text.</returns>
    internal static string Playlist(TrickplayDto layout, Guid itemId, string? apiKey)
    {
        const string decimalFormat = "{0:0.###}";
        var perTile = layout.Columns * layout.Rows;
        var thumbnailSeconds = layout.IntervalMs / 1000d;
        var tileCount = (int)Math.Ceiling((double)layout.ThumbnailCount / perTile);
        var builder = new StringBuilder(128)
            .AppendLine("#EXTM3U")
            .Append("#EXT-X-TARGETDURATION:").AppendLine(tileCount.ToString(CultureInfo.InvariantCulture))
            .AppendLine("#EXT-X-VERSION:7")
            .AppendLine("#EXT-X-MEDIA-SEQUENCE:1")
            .AppendLine("#EXT-X-PLAYLIST-TYPE:VOD")
            .AppendLine("#EXT-X-IMAGES-ONLY");
        for (var i = 0; i < tileCount; i++)
        {
            // All tiles before the last hold a full grid; the last holds what is left.
            var inTile = i == tileCount - 1 ? layout.ThumbnailCount - (i * perTile) : perTile;
            builder
                .Append("#EXTINF:").AppendFormat(CultureInfo.InvariantCulture, decimalFormat, thumbnailSeconds * inTile).AppendLine(",")
                .Append("#EXT-X-TILES:RESOLUTION=").Append(layout.ThumbnailWidth).Append('x').Append(layout.ThumbnailHeight)
                .Append(",LAYOUT=").Append(layout.Columns).Append('x').Append(layout.Rows)
                .Append(",DURATION=").AppendFormat(CultureInfo.InvariantCulture, decimalFormat, thumbnailSeconds).AppendLine()
                .Append(i.ToString(CultureInfo.InvariantCulture)).Append(".jpg?MediaSourceId=").Append(itemId.ToString("N", CultureInfo.InvariantCulture));
            if (!string.IsNullOrEmpty(apiKey))
            {
                builder.Append("&ApiKey=").Append(Uri.EscapeDataString(apiKey));
            }

            builder.AppendLine();
        }

        return builder.AppendLine("#EXT-X-ENDLIST").ToString();
    }

    private static async Task<IResult> PlaylistAsync(
        Guid itemId, int width, HttpContext context, ClaimsPrincipal user, [FromServices] IItemBrowseQueries queries, [FromServices] ITrickplayReader reader, CancellationToken cancellationToken)
    {
        if (!await IsVisibleAsync(itemId, user, queries, cancellationToken) || await reader.GetAsync(itemId, cancellationToken) is not { } layout
            || layout.ThumbnailWidth != width || layout.ThumbnailCount <= 0)
        {
            return Results.NotFound();
        }

        // Players that fetch the tiles without headers need the key in the URL; it is echoed only when this request had one.
        var query = context.Request.Query;
        var apiKey = query["ApiKey"].ToString() is { Length: > 0 } a ? a : query["api_key"].ToString();
        return Results.Text(Playlist(layout, itemId, apiKey), "application/vnd.apple.mpegurl", Encoding.UTF8);
    }

    private static async Task<IResult> TileAsync(
        Guid itemId, int width, int index, ClaimsPrincipal user, [FromServices] IItemBrowseQueries queries, [FromServices] ITrickplayReader reader, CancellationToken cancellationToken)
    {
        if (!await IsVisibleAsync(itemId, user, queries, cancellationToken) || await reader.GetAsync(itemId, cancellationToken) is not { } layout
            || layout.ThumbnailWidth != width
            || await reader.GetSheetAsync(itemId, index, TrickplayImageFormat.Jpeg, cancellationToken) is not { } sheet)
        {
            return Results.NotFound();
        }

        return Results.File(sheet.Path, sheet.ContentType, enableRangeProcessing: false);
    }

    private static async Task<bool> IsVisibleAsync(Guid itemId, ClaimsPrincipal user, IItemBrowseQueries queries, CancellationToken cancellationToken) =>
        Guid.TryParse(user.FindFirstValue(CompatClaims.Profile), out var profile) && await queries.GetAsync(itemId, profile, cancellationToken) is not null;
}
