// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Stratos.Core.Items.Queries;
using Stratos.Plugin.JellyfinCompat.Browsing;
using Stratos.Plugin.JellyfinCompat.Json;
using Stratos.Plugin.JellyfinCompat.Model;
using Stratos.Sdk.Playback;

namespace Stratos.Plugin.JellyfinCompat.Endpoints;

internal static partial class CompatExtrasEndpoints
{
    private static async Task<IResult> MediaSegmentsAsync(
        Guid itemId, ClaimsPrincipal user, [FromServices] ItemSegmentsQuery query,
        [FromQuery] CompatSegmentKind[]? includeSegmentTypes, CancellationToken cancellationToken)
    {
        var segments = await query.GetAsync(itemId, Profile(user), cancellationToken);
        if (segments is null)
        {
            return Results.NotFound();
        }

        var result = segments.Select(segment => MapMediaSegment(itemId, segment))
            .Where(segment => includeSegmentTypes is not { Length: > 0 } || includeSegmentTypes.Contains(segment.Type))
            .ToArray();
        return Results.Json(new QueryResult<CompatSegment>(result, result.Length, 0), CompatJson.Options);
    }

    private static CompatSegment MapMediaSegment(Guid itemId, ItemSegmentDto segment)
    {
        var kind = segment.Kind switch
        {
            ItemSegmentKind.Intro => CompatSegmentKind.Intro,
            ItemSegmentKind.Credits => CompatSegmentKind.Outro,
            ItemSegmentKind.Recap => CompatSegmentKind.Recap,
            ItemSegmentKind.Preview => CompatSegmentKind.Preview,
            _ => CompatSegmentKind.Unknown,
        };
        var key = string.Create(CultureInfo.InvariantCulture, $"segment:{itemId:N}:{kind}:{segment.StartMs}:{segment.EndMs}");
        var id = new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(key)).AsSpan(0, 16));
        return new CompatSegment(id, itemId, kind, BaseItemMapper.ToTicks(segment.StartMs), BaseItemMapper.ToTicks(segment.EndMs));
    }

    private enum CompatSegmentKind
    {
        Unknown,
        Commercial,
        Preview,
        Recap,
        Outro,
        Intro,
    }

    private sealed record CompatSegment(Guid Id, Guid ItemId, CompatSegmentKind Type, long StartTicks, long EndTicks);
}
