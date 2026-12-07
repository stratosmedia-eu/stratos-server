// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Changes a profile's name, kind, and language, for an account admin of its account.</summary>
/// <param name="accounts">Loads and stores the account.</param>
/// <param name="signIns">Takes the profile away from the devices on it when it loses the account-admin right.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// When the profile loses the account-admin right, its sign-ins are detached (<see cref="ProfileSignIns"/>): the
/// access tokens that carry the right stop working at once, and the devices choose the profile again. The same happens
/// to every profile without a PIN when this change gives the account its first kids profile (PROF-12).
/// </remarks>
public sealed class UpdateProfileHandler(IAccountRepository accounts, ProfileSignIns signIns, TimeProvider time)
{
    /// <summary>Replaces the profile's details. Its PIN and rating group stay.</summary>
    /// <param name="accountId">The identifier of the caller's account.</param>
    /// <param name="profileId">The identifier of the profile, which must belong to that account.</param>
    /// <param name="request">The new values.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="ProfileErrors.NotFound"/> (also for a profile of another account), <see cref="ProfileErrors.NameInvalid"/>,
    /// <see cref="ProfileErrors.NameTaken"/>, <see cref="ProfileErrors.KidCannotBeAdmin"/>, <see cref="ProfileErrors.LanguageInvalid"/>,
    /// or <see cref="AccountErrors.AdminProfileRequired"/> when the account would lose its last account admin.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, Guid profileId, UpdateProfileRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        var profile = account?.Profiles.FirstOrDefault(each => each.Id == profileId);
        if (account is null || profile is null)
        {
            return ProfileErrors.NotFound(profileId);
        }

        var now = time.GetUtcNow();
        var updated = profile.With(request.Name, request.IsAccountAdmin, request.IsKid, request.Language, now);
        if (updated.IsFailure)
        {
            return updated.Error;
        }

        var changed = account.WithProfiles(account.Profiles.Select(each => each.Id == profileId ? updated.Value : each), now);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        // PROF-12: a PIN-less admin profile could otherwise be opened by anyone who sets its first PIN, so the first kids
        // profile waits until every account-admin profile has a PIN.
        if (changed.Value.RequiresPins && changed.Value.Profiles.Any(each => each.IsAccountAdmin && each.PinHash is null)
            && (!account.RequiresPins || (updated.Value.IsAccountAdmin && !profile.IsAccountAdmin)))
        {
            return PinErrors.AdminPinRequired;
        }

        var stored = await accounts.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false);
        if (stored.IsSuccess && profile.IsAccountAdmin && !updated.Value.IsAccountAdmin)
        {
            await signIns.DetachAsync(profileId, cancellationToken).ConfigureAwait(false);
        }

        if (stored.IsSuccess && changed.Value.RequiresPins && !account.RequiresPins)
        {
            await signIns.DetachUnprotectedAsync(changed.Value, cancellationToken).ConfigureAwait(false);
        }

        return stored;
    }
}
