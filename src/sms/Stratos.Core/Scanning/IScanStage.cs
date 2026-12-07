// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Scanning;

/// <summary>
/// One stage of the scan pipeline after discovery and resolving (LIB-03.2): probe (ENG-03), metadata (VID-02),
/// images (VID-04). Each feature registers its stage; the scan runs the registered ones in the order of
/// <see cref="ScanPhase"/>, and skips a phase nobody registered.
/// </summary>
/// <remarks>
/// A stage works on one item and may fail for it alone: the item keeps its place in the pipeline and is retried later,
/// with a growing wait, while the other items go on. A stage must be safe to run again for an item it already handled. Several stages may share a phase (the video and
/// the music plugin both fetch images): each returns success at once for a library of another media type.
/// </remarks>
public interface IScanStage
{
    /// <summary>Gets the phase this stage is: <see cref="ScanPhase.Probing"/>, <see cref="ScanPhase.FetchingMetadata"/>, or <see cref="ScanPhase.FetchingImages"/>.</summary>
    ScanPhase Phase { get; }

    /// <summary>Runs the stage for one item.</summary>
    /// <param name="library">The library of the item.</param>
    /// <param name="item">The item, as stored now.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or the reason it failed for this item (it is retried).</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<Result> RunAsync(Library library, MediaItem item, CancellationToken cancellationToken = default);
}
