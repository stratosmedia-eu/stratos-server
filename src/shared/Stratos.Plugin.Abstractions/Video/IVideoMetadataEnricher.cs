// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Plugin.Abstractions.Extensions;
using Stratos.Plugin.Abstractions.Metadata;

namespace Stratos.Plugin.Abstractions.Video;

/// <summary>
/// Extension point of the Video domain: adds to or corrects the metadata of a movie, series, season, or
/// episode after the metadata providers have answered and before it is stored.
/// </summary>
/// <remarks>
/// Enrichers run one after the other in <see cref="IExtension.Priority"/> order; each receives what the
/// one before it returned. An enricher that fails or takes too long is left out and the others still run,
/// so it must not rely on side effects of its own having happened.
/// </remarks>
public interface IVideoMetadataEnricher : IExtension
{
    /// <summary>Adds to or corrects the metadata of one item.</summary>
    /// <param name="request">Which item the metadata belongs to.</param>
    /// <param name="metadata">The metadata so far.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The metadata to continue with: a changed copy, or <paramref name="metadata"/> itself when the
    /// enricher has nothing to add.
    /// </returns>
    /// <exception cref="OperationCanceledException">
    /// Thrown when <paramref name="cancellationToken"/> is canceled.
    /// </exception>
    Task<ItemMetadata> EnrichAsync(MetadataRequest request, ItemMetadata metadata, CancellationToken cancellationToken = default);
}
