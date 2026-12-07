// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Queries;
using Stratos.Plugin.Ebooks.Data;
using Stratos.Sdk;

namespace Stratos.Plugin.Ebooks.Queries;

/// <summary>Filters ebook progress through the same profile visibility query as item browsing.</summary>
/// <param name="ebooks">The profile-scoped ebook positions.</param>
/// <param name="items">The profile-visible item query.</param>
internal sealed class EbookReadingQueries(IEbookStore ebooks, IItemBrowseQueries items) : IEbookReadingQueries
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<EbookContinueReadingItem>> ListContinueReadingAsync(Guid profileId, int limit, CancellationToken cancellationToken = default)
    {
        var progress = await ebooks.ListContinueReadingAsync(profileId, limit, cancellationToken).ConfigureAwait(false);
        var result = new List<EbookContinueReadingItem>(Math.Min(progress.Count, limit));
        foreach (var entry in progress)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var item = await items.GetAsync(entry.BookId, profileId, cancellationToken).ConfigureAwait(false);
            if (item is not null && item.Kind == ItemKind.Book)
            {
                result.Add(new EbookContinueReadingItem(item, entry.Cfi, entry.Percentage, entry.UpdatedAt));
                if (result.Count == limit)
                {
                    break;
                }
            }
        }

        return result;
    }
}
