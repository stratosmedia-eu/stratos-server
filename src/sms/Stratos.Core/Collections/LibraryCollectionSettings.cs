// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Collections;

/// <summary>The collection switches of one library (COLL-02, COLL-03).</summary>
/// <param name="Automatic">Whether collections are created automatically from the sources (TMDb collections for films).</param>
/// <param name="MinTitles">An automatic collection is created only when at least this many titles of the library belong to it.</param>
/// <param name="Collapse">Whether the library lists a collection once instead of its titles (COLL-03).</param>
public sealed record LibraryCollectionSettings(bool Automatic, int MinTitles, bool Collapse)
{
    /// <summary>The largest <see cref="MinTitles"/>.</summary>
    public const int MaxMinTitles = 100;

    /// <summary>The settings of a library that has never set them: nothing automatic, from two titles, no collapsing.</summary>
    public static LibraryCollectionSettings Default { get; } = new(false, 2, false);

    /// <summary>Checks the settings.</summary>
    /// <param name="automatic">Whether collections are created automatically.</param>
    /// <param name="minTitles">The fewest titles of an automatic collection, 1 to <see cref="MaxMinTitles"/>.</param>
    /// <param name="collapse">Whether the library lists collections instead of their titles.</param>
    /// <returns>The settings, or <see cref="CollectionErrors.MinTitlesInvalid"/>.</returns>
    public static Result<LibraryCollectionSettings> Create(bool automatic, int minTitles, bool collapse) =>
        minTitles is < 1 or > MaxMinTitles ? CollectionErrors.MinTitlesInvalid : new LibraryCollectionSettings(automatic, minTitles, collapse);
}
