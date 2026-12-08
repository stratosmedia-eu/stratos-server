// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.People;

/// <summary>Stores person records and reads their credits (VID-08.2c). Both database providers implement it.</summary>
public interface IPersonStore
{
    /// <summary>Gets a person's record.</summary>
    /// <param name="personId">The person.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The record, or <c>null</c> when there is no such person.</returns>
    Task<PersonRecord?> GetAsync(Guid personId, CancellationToken cancellationToken = default);

    /// <summary>Tells whether the person has a credit in an item the profile may see (the visibility filter, D-13).</summary>
    /// <param name="personId">The person.</param>
    /// <param name="profileId">The profile that asks.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when an item the profile may see credits the person.</returns>
    Task<bool> HasVisibleCreditAsync(Guid personId, Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Searches people by name or UUID, only when they have a credit the profile may see.</summary>
    /// <param name="profileId">The profile that asks.</param>
    /// <param name="name">A literal substring of the person's name, or null for all names.</param>
    /// <param name="offset">How many people to skip.</param>
    /// <param name="limit">The maximum number to return. Zero requests just the count.</param>
    /// <param name="personId">Only this person when supplied.</param>
    /// <param name="includeTotal">Whether to count all matching people.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The page by name, and its total when requested.</returns>
    Task<(IReadOnlyList<PersonSearchHit> Items, int Total)> SearchAsync(
        Guid profileId, string? name, int offset, int limit, Guid? personId = null, bool includeTotal = true,
        CancellationToken cancellationToken = default);

    /// <summary>Stores the fetched fields of a person's record; the name and the credits are not changed here.</summary>
    /// <param name="record">The record.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the record is stored.</returns>
    Task SaveRecordAsync(PersonRecord record, CancellationToken cancellationToken = default);

    /// <summary>Lists a person's credits in items the profile may see (the visibility filter, D-13), by title.</summary>
    /// <param name="personId">The person.</param>
    /// <param name="profileId">The profile that asks.</param>
    /// <param name="offset">How many to skip.</param>
    /// <param name="limit">How many at most.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The page of credits, and how many there are in all.</returns>
    Task<(IReadOnlyList<PersonCredit> Items, int Total)> ListCreditsAsync(Guid personId, Guid profileId, int offset, int limit, CancellationToken cancellationToken = default);
}
