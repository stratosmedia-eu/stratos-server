// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Jobs.Backfill;
using Stratos.Core.Subtitles;
using Stratos.Sdk;

namespace Stratos.MediaServer.Subtitles;

/// <summary>Lets the backfill queue the subtitle extraction for films and episodes whose text tracks are not all cached (D6).</summary>
/// <param name="subtitles">The subtitle service that knows the cache.</param>
internal sealed class SubtitleExtractBackfillSource(SubtitleService subtitles) : IAnalysisBackfillSource
{
    /// <inheritdoc/>
    public string Name => "subtitles";

    /// <inheritdoc/>
    public string JobKind => SubtitleExtractJobHandler.JobKind;

    /// <inheritdoc/>
    public IReadOnlyCollection<ItemKind> ItemKinds { get; } = [ItemKind.Movie, ItemKind.MoviePart, ItemKind.Episode];

    /// <summary>Always offered, as the trickplay source is: a missing FFmpeg is reported by the job, which only logs.</summary>
    /// <returns><c>true</c>.</returns>
    public bool IsAvailable() => true;

    /// <inheritdoc/>
    public Task<bool> HasResultAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        subtitles.EmbeddedTextCachedAsync(itemId, SubtitleFormat.WebVtt, cancellationToken);
}
