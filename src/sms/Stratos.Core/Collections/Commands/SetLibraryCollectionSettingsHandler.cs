// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Libraries;
using Stratos.Core.Results;

namespace Stratos.Core.Collections.Commands;

/// <summary>Sets the collection switches of a library (COLL-02, COLL-03).</summary>
/// <param name="store">Keeps the switches.</param>
public sealed class SetLibraryCollectionSettingsHandler(ICollectionAutomationStore store)
{
    /// <summary>Sets the switches.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="automatic">Whether collections are created automatically.</param>
    /// <param name="minTitles">The fewest titles of an automatic collection, 1 to 100.</param>
    /// <param name="collapse">Whether the library lists collections instead of their titles.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The stored settings, <see cref="CollectionErrors.MinTitlesInvalid"/>, or <see cref="LibraryErrors.NotFound(Guid)"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<LibraryCollectionSettings>> HandleAsync(Guid libraryId, bool automatic, int minTitles, bool collapse, CancellationToken cancellationToken = default)
    {
        var settings = LibraryCollectionSettings.Create(automatic, minTitles, collapse);
        if (settings.IsFailure)
        {
            return settings.Error;
        }

        return await store.SetSettingsAsync(libraryId, settings.Value, cancellationToken).ConfigureAwait(false)
            ? settings.Value
            : LibraryErrors.NotFound(libraryId);
    }
}
