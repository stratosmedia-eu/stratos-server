// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Events;
using Stratos.Core.Results;

namespace Stratos.Core.RatingGroups.Commands;

/// <summary>Moves profiles in and out of rating groups, inside the caller's own account.</summary>
/// <param name="groups">Keeps the groups.</param>
/// <param name="accounts">Finds the account's profiles.</param>
/// <param name="events">Publishes <see cref="AccountAccessChanged"/>, so the account's open hub connections end (GAPS #66).</param>
/// <param name="time">The clock.</param>
public sealed class RatingGroupMembershipHandler(IRatingGroupStore groups, IAccountRepository accounts, IEventPublisher events, TimeProvider time)
{
    /// <summary>Puts a profile into a group, taking it out of the group it was in.</summary>
    /// <param name="accountId">The caller's account.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="RatingGroupErrors.NotFound"/> or <see cref="ProfileErrors.NotFound"/> (also for a group or profile of
    /// another account).
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> AssignAsync(Guid accountId, Guid groupId, Guid profileId, CancellationToken cancellationToken = default)
    {
        if (await groups.GetAsync(accountId, groupId, cancellationToken).ConfigureAwait(false) is null)
        {
            return RatingGroupErrors.NotFound(groupId);
        }

        if (!await HasProfileAsync(accountId, profileId, cancellationToken).ConfigureAwait(false))
        {
            return ProfileErrors.NotFound(profileId);
        }

        if (!await groups.AssignAsync(accountId, groupId, profileId, cancellationToken).ConfigureAwait(false))
        {
            return ProfileErrors.NotFound(profileId);
        }

        await events.PublishAsync(new AccountAccessChanged(accountId, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    /// <summary>Takes a profile out of a group. A profile that is not in the group stays where it is, and the call still succeeds.</summary>
    /// <param name="accountId">The caller's account.</param>
    /// <param name="groupId">The group.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="RatingGroupErrors.NotFound"/> or <see cref="ProfileErrors.NotFound"/> (also for a group or profile of
    /// another account).
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> UnassignAsync(Guid accountId, Guid groupId, Guid profileId, CancellationToken cancellationToken = default)
    {
        if (await groups.GetAsync(accountId, groupId, cancellationToken).ConfigureAwait(false) is null)
        {
            return RatingGroupErrors.NotFound(groupId);
        }

        if (!await HasProfileAsync(accountId, profileId, cancellationToken).ConfigureAwait(false))
        {
            return ProfileErrors.NotFound(profileId);
        }

        await groups.UnassignAsync(accountId, groupId, profileId, cancellationToken).ConfigureAwait(false);
        await events.PublishAsync(new AccountAccessChanged(accountId, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }

    private async Task<bool> HasProfileAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken) =>
        await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false) is { } account
        && account.Profiles.Any(profile => profile.Id == profileId);
}
