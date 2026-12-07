// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Jobs.Backfill;

/// <summary>What the backfill reads from the database: the items to look at, and how many jobs wait.</summary>
public interface IAnalysisBackfillStore
{
    /// <summary>Lists the identifiers of items that have a file, in identifier order, after a cursor.</summary>
    /// <param name="libraryId">Only items of this library; every library when <c>null</c>.</param>
    /// <param name="kinds">The item kinds to list.</param>
    /// <param name="after">The last identifier of the previous page; from the start when <c>null</c>.</param>
    /// <param name="limit">The most identifiers to return.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The identifiers, oldest first.</returns>
    Task<IReadOnlyList<Guid>> ListItemIdsAsync(
        Guid? libraryId, IReadOnlyCollection<ItemKind> kinds, Guid? after, int limit, CancellationToken cancellationToken = default);

    /// <summary>Counts the queued and running jobs of a kind.</summary>
    /// <param name="jobKind">The job kind.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The number of jobs.</returns>
    Task<int> CountOpenJobsAsync(string jobKind, CancellationToken cancellationToken = default);
}
