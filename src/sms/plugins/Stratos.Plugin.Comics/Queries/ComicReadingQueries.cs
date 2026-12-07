// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Queries;
using Stratos.Plugin.Comics.Data;
using Stratos.Sdk;

namespace Stratos.Plugin.Comics.Queries;

/// <summary>Reads comic progress and resolves its items through the profile visibility query.</summary>
internal sealed class ComicReadingQueries(IComicStore comics, IItemBrowseQueries items) : IComicReadingQueries
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<ComicContinueReadingItem>> ListContinueReadingAsync(Guid profileId, int limit, CancellationToken cancellationToken = default)
    {
        var progress = await comics.ListContinueReadingAsync(profileId, limit, cancellationToken).ConfigureAwait(false);
        List<ComicContinueReadingItem> visible = [];
        foreach (var state in progress)
        {
            var item = await items.GetAsync(state.IssueId, profileId, cancellationToken).ConfigureAwait(false);
            if (item is not null && item.Kind == ItemKind.ComicIssue)
            {
                visible.Add(new ComicContinueReadingItem(item, state.Page, state.PageCount, state.UpdatedAt));
            }
        }

        return visible;
    }
}
