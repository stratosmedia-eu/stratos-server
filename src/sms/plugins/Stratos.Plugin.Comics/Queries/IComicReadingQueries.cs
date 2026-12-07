// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Items.Queries;

namespace Stratos.Plugin.Comics.Queries;

/// <summary>Combines Comics page progress with the profile-visible item view.</summary>
public interface IComicReadingQueries
{
    /// <summary>Lists the profile's visible issues that remain to read, most recently updated first.</summary>
    Task<IReadOnlyList<ComicContinueReadingItem>> ListContinueReadingAsync(Guid profileId, int limit, CancellationToken cancellationToken = default);
}

/// <summary>An issue and its page reading position.</summary>
/// <param name="Item">The visible issue.</param>
/// <param name="Page">The last page read.</param>
/// <param name="PageCount">The page count when progress was saved.</param>
/// <param name="UpdatedAt">When the progress last changed.</param>
public sealed record ComicContinueReadingItem(BrowseItem Item, int Page, int PageCount, DateTimeOffset UpdatedAt);
