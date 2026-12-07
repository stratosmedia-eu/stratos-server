// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.ExternalRatings;

/// <summary>Stores the ratings an item has from outside services (VID-08.3a). Both database providers implement it.</summary>
public interface IExternalRatingStore
{
    /// <summary>Lists the external ratings of an item, by source name.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The ratings; empty when none are stored.</returns>
    Task<IReadOnlyList<ExternalRating>> ListAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Replaces all external ratings of an item.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="ratings">The ratings; each must belong to <paramref name="itemId"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are stored.</returns>
    /// <exception cref="ArgumentException">Thrown when a rating belongs to another item.</exception>
    Task ReplaceAsync(Guid itemId, IReadOnlyList<ExternalRating> ratings, CancellationToken cancellationToken = default);
}
