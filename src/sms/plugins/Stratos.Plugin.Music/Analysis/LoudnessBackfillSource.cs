// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Jobs.Backfill;
using Stratos.Sdk;

namespace Stratos.Plugin.Music.Analysis;

/// <summary>Lets the backfill queue loudness and waveform analysis for tracks that have none.</summary>
/// <param name="store">Keeps the analysis.</param>
internal sealed class LoudnessBackfillSource(IAnalysisStore store) : IAnalysisBackfillSource
{
    /// <inheritdoc/>
    public string Name => "loudness";

    /// <inheritdoc/>
    public string JobKind => AnalyzeTrackJobHandler.JobKind;

    /// <inheritdoc/>
    public IReadOnlyCollection<ItemKind> ItemKinds { get; } = [ItemKind.Track];

    /// <inheritdoc/>
    public bool IsAvailable() => true;

    /// <inheritdoc/>
    public async Task<bool> HasResultAsync(Guid itemId, CancellationToken cancellationToken = default) =>
        await store.GetTrackAsync(itemId, cancellationToken).ConfigureAwait(false) is not null;
}
