// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Collections;

/// <summary>Loads and stores <see cref="Collection"/> aggregates (COLL-01): the collection with its members and exclusions.</summary>
public interface ICollectionRepository
{
    /// <summary>Gets a collection with its members and exclusions, whoever owns it.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The collection, or <c>null</c>.</returns>
    Task<Collection?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Finds the automatic collection of a source (COLL-02).</summary>
    /// <param name="source">The source.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The collection, or <c>null</c>.</returns>
    Task<Collection?> FindBySourceAsync(CollectionSource source, CancellationToken cancellationToken = default);

    /// <summary>Stores a new collection with its members, in one transaction.</summary>
    /// <param name="collection">The collection.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task AddAsync(Collection collection, CancellationToken cancellationToken = default);

    /// <summary>Stores a changed collection: its fields, its members in order, and its exclusions, in one transaction.</summary>
    /// <param name="collection">The collection.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when it was stored; <c>false</c> when it no longer exists.</returns>
    Task<bool> UpdateAsync(Collection collection, CancellationToken cancellationToken = default);

    /// <summary>Deletes a collection. Its titles stay in their libraries.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when it existed.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
