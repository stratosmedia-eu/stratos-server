// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections;
using Stratos.Plugin.Comics.Model;

namespace Stratos.Plugin.Comics.Data;

/// <summary>The comics plugin's tables: each issue's details, credits, and pages (CMX-01).</summary>
public interface IComicStore
{
    /// <summary>Stores an issue's details, replacing its credits and pages, in one transaction. The issue's item must exist.</summary>
    /// <param name="issue">The details.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the details are stored.</returns>
    Task SaveIssueAsync(ComicDetails issue, CancellationToken cancellationToken = default);

    /// <summary>Gets an issue's details.</summary>
    /// <param name="issueId">The issue's item.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The details, or <c>null</c> when none were stored.</returns>
    Task<ComicDetails?> GetIssueAsync(Guid issueId, CancellationToken cancellationToken = default);

    /// <summary>Groups a library's comic issues by the selected normalized ComicInfo collection field.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="sourceKind">Either <see cref="CollectionSource.ComicStoryArc"/> or <see cref="CollectionSource.ComicSeriesGroup"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Groups ordered by key, with issue IDs ordered by ID.</returns>
    Task<IReadOnlyList<CollectionGroup>> ListCollectionGroupsAsync(Guid libraryId, string sourceKind, CancellationToken cancellationToken = default);

    /// <summary>Saves the last page a profile read in an issue.</summary>
    Task SaveReadingProgressAsync(ComicReadingProgress progress, CancellationToken cancellationToken = default);

    /// <summary>Gets one profile's reading progress for an issue.</summary>
    Task<ComicReadingProgress?> GetReadingProgressAsync(Guid profileId, Guid issueId, CancellationToken cancellationToken = default);

    /// <summary>Lists a profile's unfinished comic reading, newest activity first.</summary>
    Task<IReadOnlyList<ComicReadingProgress>> ListContinueReadingAsync(Guid profileId, int limit, CancellationToken cancellationToken = default);
}
