// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Items.Texts;

/// <summary>Stores the texts and genres of items (VID-07). Both database providers implement it.</summary>
public interface IItemTextStore
{
    /// <summary>Gets the texts of an item.</summary>
    /// <param name="itemId">The item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The texts, or <see langword="null"/> when none are stored.</returns>
    Task<ItemTexts?> GetAsync(Guid itemId, CancellationToken cancellationToken = default);

    /// <summary>Gets the texts of several items with two queries, however many items there are (CAPI-11).</summary>
    /// <param name="itemIds">The items.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The texts by item id; an item without texts is not in it.</returns>
    Task<IReadOnlyDictionary<Guid, ItemTexts>> ListAsync(IReadOnlyCollection<Guid> itemIds, CancellationToken cancellationToken = default);

    /// <summary>Replaces the texts and genres of an item.</summary>
    /// <param name="texts">The texts; they replace what the item had.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when they are stored.</returns>
    Task SetAsync(ItemTexts texts, CancellationToken cancellationToken = default);
}
