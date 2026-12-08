// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.People;

/// <summary>Stores the cast and crew of items (VID-07). Both database providers implement it.</summary>
public interface IItemPeopleStore
{
    /// <summary>Lists the people of an item in credits order.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The people with their stored person identifiers, or an empty list when there are no credits.</returns>
    Task<IReadOnlyList<ItemPerson>> ListAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Replaces all people of an item.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="people">The people; each must belong to <paramref name="itemId"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are stored.</returns>
    /// <exception cref="ArgumentException">Thrown when a person belongs to another item.</exception>
    Task ReplaceAsync(Guid itemId, IReadOnlyList<ItemPerson> people, CancellationToken cancellationToken = default);
}
