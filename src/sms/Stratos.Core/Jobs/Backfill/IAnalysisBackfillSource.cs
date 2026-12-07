// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Jobs.Backfill;

/// <summary>
/// One kind of analysis the backfill can queue for items that were in a library before the analysis existed (GAPS #58):
/// trickplay sprites, intro fingerprints, loudness and waveforms. A feature registers one; the backfill treats all alike.
/// </summary>
public interface IAnalysisBackfillSource
{
    /// <summary>Gets the name an admin uses to ask for this analysis (<c>trickplay</c>, <c>fingerprints</c>, <c>loudness</c>).</summary>
    string Name { get; }

    /// <summary>Gets the kind of the background job that does the work.</summary>
    string JobKind { get; }

    /// <summary>Gets the item kinds the analysis applies to.</summary>
    IReadOnlyCollection<ItemKind> ItemKinds { get; }

    /// <summary>Tells whether the analysis can run on this server now (for example, <c>fpcalc</c> is installed).</summary>
    /// <returns><c>true</c> when it can.</returns>
    bool IsAvailable();

    /// <summary>Tells whether an item already has a result, so that no job is needed.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when a result exists. It may be out of date: a changed file queues its own job.</returns>
    Task<bool> HasResultAsync(Guid itemId, CancellationToken cancellationToken = default);
}
