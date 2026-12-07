// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.SignIns;
using Stratos.Core.Events;
using Stratos.Core.Results;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Removes a profile, with its history and resume points, for an account admin of its account.</summary>
/// <param name="accounts">Loads and stores the account.</param>
/// <param name="signIns">Takes the profile away from the devices on it, and ends their access tokens for it at once.</param>
/// <param name="time">The clock.</param>
/// <param name="events">Publishes <see cref="AccountAccessChanged"/>, so the account's open hub connections end (GAPS #66).</param>
public sealed class DeleteProfileHandler(IAccountRepository accounts, ProfileSignIns signIns, TimeProvider time, IEventPublisher events)
{
    /// <summary>Removes the profile.</summary>
    /// <param name="accountId">The identifier of the caller's account.</param>
    /// <param name="profileId">The identifier of the profile, which must belong to that account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="ProfileErrors.NotFound"/> (also for a profile of another account), or
    /// <see cref="AccountErrors.AdminProfileRequired"/> for the account's last account admin.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, Guid profileId, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (account is null || account.Profiles.All(each => each.Id != profileId))
        {
            return ProfileErrors.NotFound(profileId);
        }

        var changed = account.WithProfiles(account.Profiles.Where(each => each.Id != profileId), time.GetUtcNow());
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        // Before the profile goes: deleting it clears the sign-ins' profile in the database, and then they cannot be found.
        await signIns.DetachAsync(profileId, cancellationToken).ConfigureAwait(false);
        var stored = await accounts.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false);
        if (stored.IsSuccess)
        {
            // Once more after: a token issued for the profile in between is ended too.
            await signIns.DetachAsync(profileId, cancellationToken).ConfigureAwait(false);
            await events.PublishAsync(new AccountAccessChanged(accountId, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        }

        return stored;
    }
}
