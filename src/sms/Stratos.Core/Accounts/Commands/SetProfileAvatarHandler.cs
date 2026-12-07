// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Changes a profile's avatar, for the profile itself or an account admin of its account (PROF-09).</summary>
/// <param name="accounts">Loads and stores the account.</param>
/// <param name="time">The clock.</param>
/// <remarks>A server admin who is not an account admin of the account has no right here (D-13): the server manages the server, the household manages its profiles.</remarks>
public sealed class SetProfileAvatarHandler(IAccountRepository accounts, TimeProvider time)
{
    /// <summary>Stores the avatar.</summary>
    /// <param name="accountId">The identifier of the caller's account.</param>
    /// <param name="callerProfileId">The identifier of the profile the caller chose.</param>
    /// <param name="targetProfileId">The identifier of the profile to change; must belong to the caller's account.</param>
    /// <param name="avatarId">The identifier of the new avatar in the <see cref="AvatarCatalog"/>.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="ProfileErrors.NotFound"/> (also for a profile of another account),
    /// <see cref="ProfileErrors.AvatarNotAllowed"/>, or <see cref="ProfileErrors.AvatarInvalid"/>.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, Guid callerProfileId, Guid targetProfileId, string? avatarId, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        var target = account?.Profiles.FirstOrDefault(each => each.Id == targetProfileId);
        if (account is null || target is null)
        {
            return ProfileErrors.NotFound(targetProfileId);
        }

        var caller = account.Profiles.FirstOrDefault(each => each.Id == callerProfileId);
        if (caller is null || (caller.Id != target.Id && !caller.IsAccountAdmin))
        {
            return ProfileErrors.AvatarNotAllowed;
        }

        var now = time.GetUtcNow();
        var changed = target.WithAvatar(avatarId, now);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        var updated = account.WithProfiles(account.Profiles.Select(each => each.Id == target.Id ? changed.Value : each), now);
        return updated.IsFailure ? updated.Error : await accounts.UpdateAsync(updated.Value, cancellationToken).ConfigureAwait(false);
    }
}
