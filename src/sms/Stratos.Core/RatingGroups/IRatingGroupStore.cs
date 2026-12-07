// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.RatingGroups;

/// <summary>
/// Keeps the rating groups of accounts and which profile is in which. Every call names the account, and a group of
/// another account is never found, changed, or assigned: nothing crosses accounts.
/// </summary>
public interface IRatingGroupStore
{
    /// <summary>Gets the groups of an account, with their blocked libraries and profiles.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The groups, oldest first; empty when the account has none.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<IReadOnlyList<RatingGroup>> ListAsync(Guid accountId, CancellationToken cancellationToken = default);

    /// <summary>Gets one group of an account.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The group, or <c>null</c> when it does not exist or belongs to another account.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<RatingGroup?> GetAsync(Guid accountId, Guid groupId, CancellationToken cancellationToken = default);

    /// <summary>Stores a new group with its blocked libraries. The libraries must exist.</summary>
    /// <param name="group">The group.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the group is stored.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="group"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task AddAsync(RatingGroup group, CancellationToken cancellationToken = default);

    /// <summary>Replaces the name, cap, policy, and blocked libraries of a group of the same account. Its profiles stay.</summary>
    /// <param name="group">The group with its new values.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the group was changed; <c>false</c> when it does not exist or belongs to another account.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="group"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<bool> UpdateAsync(RatingGroup group, CancellationToken cancellationToken = default);

    /// <summary>Removes a group. Its profiles are left in no group, so they are unrestricted again.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the group was removed; <c>false</c> when it does not exist or belongs to another account.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<bool> DeleteAsync(Guid accountId, Guid groupId, CancellationToken cancellationToken = default);

    /// <summary>Puts a profile into a group, taking it out of the group it was in.</summary>
    /// <param name="accountId">The account both belong to.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the profile is in the group; <c>false</c> when the group or the profile is not of this account.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<bool> AssignAsync(Guid accountId, Guid groupId, Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Takes a profile out of a group. A profile that is in another group, or in none, is left as it is.</summary>
    /// <param name="accountId">The account both belong to.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the profile was in the group and is now in none; <c>false</c> otherwise.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    Task<bool> UnassignAsync(Guid accountId, Guid groupId, Guid profileId, CancellationToken cancellationToken = default);
}
