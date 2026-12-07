// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Storage;
using Stratos.Core.Streaming;
using Stratos.Core.Subtitles;
using Stratos.MediaServer.Http;
using Stratos.Sdk.Errors;
using Stratos.Sdk.Subtitles;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>GET /api/v1/items/{id}/subtitles/{index}.{vtt|srt|ass}</c> (SUB-03.1): one subtitle track of an item, converted
/// by <see cref="ISubtitleService"/>.
/// </summary>
/// <remarks>
/// <c>index</c> is the track's index in the item's one track list (<c>MediaStreamDto.Index</c>, external subtitles last).
/// Authenticated like the stream: a stream token in the query (<c>?token=</c>, for this item) or the access token of a
/// signed-in profile. The visibility filter is applied for that profile (D-13): an item it may not see is a 404, like a
/// missing item or track. A picture subtitle answers 422 (<c>subtitle.needsBurnIn</c>).
/// </remarks>
internal static class SubtitleEndpoints
{
    /// <summary>Maps the endpoint below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapSubtitleEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/items/{id:guid}/subtitles/{index:int}.{format}", GetAsync)
            .AllowAnonymous()
            .WithTags("Items")
            .WithSummary("A subtitle track as WebVTT, SubRip, ASS, or JSON cues")
            .WithDescription(
                "The track with this index in the item's track list, in the format of the extension (vtt, srt, ass), UTF-8; json gives "
                + "{ \"cues\": [ { \"startMs\", \"endMs\", \"text\" } ] } (milliseconds, line breaks as \\n). Authenticated by a "
                + "stream token in the query (token=…) or by an access token with a chosen profile. A picture subtitle is a 422 (burn it in); an item or track "
                + "the profile may not see or that does not exist is a 404; a share that cannot be reached is a 503.")
            .Produces<byte[]>(StatusCodes.Status200OK, contentType: "text/vtt")
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
            .ProducesProblem(StatusCodes.Status503ServiceUnavailable);
        return api;
    }

    private static async Task<IResult> GetAsync(
        Guid id,
        int index,
        string format,
        HttpContext context,
        IStreamTokens tokens,
        IContentAccessPolicy access,
        ISubtitleService subtitles,
        CancellationToken cancellationToken)
    {
        var (profileId, failure) = await StreamEndpoints.ResolveProfileAsync(context, id, tokens, cancellationToken);
        if (failure is not null)
        {
            return failure;
        }

        var json = string.Equals(format, "json", StringComparison.OrdinalIgnoreCase);
        var parsed = SubtitleFormat.WebVtt;
        if ((!json && !SubtitleFormats.TryParse(format, out parsed)) || !await access.CanSeeItemAsync(profileId!.Value, id, cancellationToken))
        {
            return ProblemResult.From(SubtitleErrors.NotFound(index));
        }

        var file = await subtitles.GetAsync(id, index, parsed, cancellationToken);
        if (file.IsFailure)
        {
            return StorageErrors.IsOffline(file.Error)
                ? ProblemResult.From(file.Error) with { Status = StatusCodes.Status503ServiceUnavailable, Type = ProblemTypes.Unavailable, Title = "Unavailable" }
                : ProblemResult.From(file.Error);
        }

        context.Response.Headers.CacheControl = "private, no-cache";
        if (json)
        {
            var cues = WebVttCueParser.Parse(System.Text.Encoding.UTF8.GetString(file.Value.Content))
                .Select(cue => new SubtitleCueDto(cue.StartMs, cue.EndMs, cue.Text))
                .ToArray();
            return Results.Ok(new SubtitleCuesDto(cues));
        }

        return Results.Bytes(file.Value.Content, SubtitleFormats.ContentType(file.Value.Format));
    }
}
