// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Subtitles;
using Stratos.Plugin.Abstractions.Jobs;

namespace Stratos.MediaServer.Subtitles;

/// <summary>
/// The <c>subtitles.extract</c> job (D6): extracts every embedded text track of one item into the WebVTT cache in one FFmpeg run
/// (<see cref="SubtitleService.ExtractTextTracksAsync"/>), so the first pick of a track is instant. A failed run only logs: the
/// next pick extracts again, and the backfill asks again on its next pass.
/// </summary>
/// <param name="subtitles">The subtitle service that owns the cache and the run.</param>
/// <param name="logger">The log.</param>
internal sealed partial class SubtitleExtractJobHandler(SubtitleService subtitles, ILogger<SubtitleExtractJobHandler> logger) : IBackgroundJobHandler
{
    /// <summary>The kind of the job.</summary>
    public const string JobKind = "subtitles.extract";

    /// <inheritdoc/>
    public string Kind => JobKind;

    /// <inheritdoc/>
    public async Task<BackgroundJobResult> RunAsync(BackgroundJobContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (context.ItemId is not { } itemId)
        {
            return BackgroundJobResult.Fail("A subtitle extraction job needs an item.");
        }

        var result = await subtitles.ExtractTextTracksAsync(itemId, SubtitleFormat.WebVtt, cancellationToken).ConfigureAwait(false);
        if (result.IsFailure)
        {
            LogFailed(result.Error.Code);
        }

        return BackgroundJobResult.Success;
    }

    [LoggerMessage(Level = LogLevel.Warning, Message = "Extracting the subtitles of an item in the background failed ({Code}).")]
    private partial void LogFailed(string code);
}
