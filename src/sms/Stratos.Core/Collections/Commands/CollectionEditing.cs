// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Access;
using Stratos.Core.Collections.Queries;
using Stratos.Core.Items;
using Stratos.Core.Results;
using Stratos.Sdk;

namespace Stratos.Core.Collections.Commands;

/// <summary>What the collection commands share: who may change a collection, and which titles a person may put in one.</summary>
internal static class CollectionEditing
{
    /// <summary>
    /// Loads a collection for a change. A profile changes its own collections; a server admin changes server collections.
    /// Anyone else gets <see cref="CollectionErrors.NotFound"/> for a collection that does not exist for them, and
    /// <see cref="CollectionErrors.ServerAdminOnly"/> for a server collection they can see.
    /// </summary>
    /// <param name="collections">Loads the collection.</param>
    /// <param name="queries">Tells whether a profile sees a server collection.</param>
    /// <param name="id">The collection.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The collection, or one of the two errors.</returns>
    internal static async Task<Result<Collection>> LoadAsync(
        ICollectionRepository collections,
        ICollectionQueries queries,
        Guid id,
        CollectionEditor editor,
        CancellationToken cancellationToken)
    {
        var collection = await collections.GetByIdAsync(id, cancellationToken).ConfigureAwait(false);
        if (collection is null || (collection.ProfileId is { } owner && owner != editor.ProfileId))
        {
            return CollectionErrors.NotFound(id);
        }

        if (collection.IsServerCollection && !editor.IsServerAdmin)
        {
            return await queries.GetAsync(id, editor.ProfileId, isServerAdmin: false, cancellationToken).ConfigureAwait(false) is null
                ? CollectionErrors.NotFound(id)
                : CollectionErrors.ServerAdminOnly;
        }

        return collection;
    }

    /// <summary>Checks that the person may see every title they want to add (DECISIONS.md D-13): a title they cannot see does not exist for them.</summary>
    /// <param name="policy">The visibility filter.</param>
    /// <param name="items">Reads a title once it passed the visibility check.</param>
    /// <param name="itemIds">The titles.</param>
    /// <param name="editor">Who asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, <see cref="CollectionErrors.TooManyItems"/>, or <see cref="MediaItemErrors.NotFound"/> for the first title that fails.</returns>
    internal static async Task<Result> CheckItemsAsync(IContentAccessPolicy policy, IMediaItemRepository items, IReadOnlyList<Guid> itemIds, CollectionEditor editor, CancellationToken cancellationToken)
    {
        if (itemIds.Count > Collection.MaxItems)
        {
            return CollectionErrors.TooManyItems;
        }

        foreach (var itemId in itemIds.Distinct())
        {
            if (!await policy.CanSeeItemAsync(editor.ProfileId, itemId, cancellationToken).ConfigureAwait(false)
                || await items.GetByIdAsync(itemId, cancellationToken).ConfigureAwait(false) is not { Kind: var kind }
                || kind == ItemKind.MoviePart)
            {
                return MediaItemErrors.NotFound(itemId);
            }
        }

        return Result.Success();
    }
}
