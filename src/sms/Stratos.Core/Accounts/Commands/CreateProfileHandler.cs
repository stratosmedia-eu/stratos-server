// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Ids;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Adds a profile to an account, for one of its account admins.</summary>
/// <param name="accounts">Loads and stores the account.</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="signIns">Takes the profiles without a PIN away from the devices when this is the account's first kids profile (PROF-12).</param>
/// <param name="profileLimit">The most profiles an account may have (GAPS #44).</param>
/// <param name="time">The clock.</param>
/// <remarks>The new profile has no PIN and no rating group; both have their own calls.</remarks>
public sealed class CreateProfileHandler(IAccountRepository accounts, IIdGenerator ids, ProfileSignIns signIns, ProfileLimitSetting profileLimit, TimeProvider time)
{
    /// <summary>Adds the profile.</summary>
    /// <param name="accountId">The identifier of the caller's account.</param>
    /// <param name="request">The details of the profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The identifier of the new profile, or <see cref="AccountErrors.NotFound"/>, <see cref="AccountErrors.ProfileLimitReached"/>,
    /// <see cref="ProfileErrors.NameInvalid"/>, <see cref="ProfileErrors.NameTaken"/>, <see cref="ProfileErrors.KidCannotBeAdmin"/>,
    /// or <see cref="ProfileErrors.LanguageInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Guid>> HandleAsync(Guid accountId, CreateProfileRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return AccountErrors.NotFound(accountId);
        }

        if (account.Profiles.Count >= await profileLimit.GetAsync(cancellationToken).ConfigureAwait(false))
        {
            return AccountErrors.ProfileLimitReached;
        }

        var now = time.GetUtcNow();
        var profile = Profile.Create(
            ids.NewId(),
            ids.NewId(),
            request.Name,
            now,
            isAccountAdmin: request.IsAccountAdmin,
            isKid: request.IsKid,
            language: request.Language);
        if (profile.IsFailure)
        {
            return profile.Error;
        }

        var changed = account.WithProfiles([.. account.Profiles, profile.Value], now);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        // PROF-12: a PIN-less admin profile could otherwise be opened by anyone who sets its first PIN, so the first kids
        // profile waits until every account-admin profile has a PIN.
        if (changed.Value.RequiresPins && changed.Value.Profiles.Any(each => each.IsAccountAdmin && each.PinHash is null)
            && (!account.RequiresPins || profile.Value.IsAccountAdmin))
        {
            return PinErrors.AdminPinRequired;
        }

        var stored = await accounts.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.Error;
        }

        if (changed.Value.RequiresPins && !account.RequiresPins)
        {
            await signIns.DetachUnprotectedAsync(changed.Value, cancellationToken).ConfigureAwait(false);
        }

        return profile.Value.Id;
    }
}
