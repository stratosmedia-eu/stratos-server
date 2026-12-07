// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Results;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Sets, changes, or removes the PIN of a profile, for an account admin of its account.</summary>
/// <param name="accounts">Loads and stores the account.</param>
/// <param name="hasher">Hashes the PIN.</param>
/// <param name="attempts">The wrong-PIN counter, which a new PIN resets.</param>
/// <param name="signIns">Takes the profile away from the devices on it when a PIN is set or changed.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// A new or changed PIN detaches the profile's sign-ins (<see cref="ProfileSignIns"/>): a device that chose the profile
/// without this PIN has to choose it again with it. Removing a PIN keeps them.
/// </remarks>
public sealed class SetProfilePinHandler(IAccountRepository accounts, IPinHasher hasher, PinAttempts attempts, ProfileSignIns signIns, TimeProvider time)
{
    /// <summary>Stores the hash of a new PIN, or removes the PIN.</summary>
    /// <param name="accountId">The identifier of the caller's account.</param>
    /// <param name="profileId">The identifier of the profile, which must belong to that account.</param>
    /// <param name="pin">The new PIN, or <c>null</c> for no PIN.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="ProfileErrors.NotFound"/> (also for a profile of another account), <see cref="PinErrors.Invalid"/>, or
    /// <see cref="PinErrors.RemovalNotAllowed"/> when removing a PIN while the account has a kids profile (PROF-12).
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, Guid profileId, string? pin, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        var profile = account?.Profiles.FirstOrDefault(each => each.Id == profileId);
        if (account is null || profile is null)
        {
            return ProfileErrors.NotFound(profileId);
        }

        if (pin is not null && PinPolicy.Validate(pin) is { IsFailure: true } invalid)
        {
            return invalid;
        }

        if (pin is null && profile.PinHash is not null && account.RequiresPins)
        {
            return PinErrors.RemovalNotAllowed;
        }

        var now = time.GetUtcNow();
        var hashed = pin is null ? (PinHashResult?)null : hasher.Hash(pin, profile.PinKey);
        var updated = profile.WithPin(hashed?.PinHash, hashed?.PinKey, now);
        var changed = account.WithProfiles(account.Profiles.Select(each => each.Id == profileId ? updated : each), now);
        if (changed.IsFailure)
        {
            return changed.Error;
        }

        var stored = await accounts.UpdateAsync(changed.Value, cancellationToken).ConfigureAwait(false);
        if (stored.IsSuccess)
        {
            attempts.Reset(profileId);
            if (pin is not null)
            {
                await signIns.DetachAsync(profileId, cancellationToken).ConfigureAwait(false);
            }
        }

        return stored;
    }
}
