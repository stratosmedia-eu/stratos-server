// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Options;
using Stratos.Core.Jobs.Backfill;
using Stratos.MediaServer.Configuration;
using Stratos.Sdk;

namespace Stratos.MediaServer.Trickplay;

/// <summary>Lets the backfill queue trickplay sprites for videos that have none.</summary>
/// <param name="options">The server options (cache folder).</param>
internal sealed class TrickplayBackfillSource(IOptions<StratosOptions> options) : IAnalysisBackfillSource
{
    /// <inheritdoc/>
    public string Name => "trickplay";

    /// <inheritdoc/>
    public string JobKind => TrickplayJobHandler.JobKind;

    /// <inheritdoc/>
    public IReadOnlyCollection<ItemKind> ItemKinds { get; } = [ItemKind.Movie, ItemKind.MoviePart, ItemKind.Episode, ItemKind.HomeVideo];

    /// <inheritdoc/>
    public bool IsAvailable() => true;

    /// <inheritdoc/>
    public Task<bool> HasResultAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        Task.FromResult(File.Exists(Path.Combine(options.Value.CacheDir, "trickplay", itemId.ToString("N"), TrickplayManifest.FileName)));
}
