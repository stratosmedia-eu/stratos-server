// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Results;

namespace Stratos.Core.Accounts.Commands;

/// <summary>
/// Sets the first PIN of a profile that has none while its account has a kids profile (PROF-12): the step a client shows
/// when such a profile is picked, before it opens. It can only add a PIN to an unprotected profile; it never changes or
/// removes one, so it gives no way past a PIN that exists.
/// </summary>
/// <param name="accounts">Finds the profile and stores the PIN, only while the profile still has none.</param>
/// <param name="hasher">Hashes the PIN.</param>
/// <param name="attempts">The wrong-PIN counter, which a new PIN resets.</param>
/// <param name="signIns">Takes the profile away from the devices that chose it without a PIN.</param>
/// <param name="time">The clock.</param>
public sealed class SetFirstProfilePinHandler(IAccountRepository accounts, IPinHasher hasher, PinAttempts attempts, ProfileSignIns signIns, TimeProvider time)
{
    /// <summary>Sets the first PIN.</summary>
    /// <param name="accountId">The signed-in account.</param>
    /// <param name="profileId">The profile, which must belong to that account.</param>
    /// <param name="pin">The new PIN, 4 to 8 digits; <c>null</c> is refused as invalid (this step never removes a PIN).</param>
    /// <param name="callerProfileId">The profile the caller's token holds, or <c>null</c> when it has none yet.</param>
    /// <param name="callerIsAccountAdmin">Whether the caller is an account admin (or server admin).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, <see cref="ProfileErrors.NotFound"/> (also for a profile of another account), <see cref="PinErrors.Invalid"/>,
    /// <see cref="PinErrors.FirstNotAllowed"/> when the caller holds another profile and is no account admin (a kids profile
    /// must not set the PIN of the adult's profile), or
    /// <see cref="PinErrors.AlreadySet"/> when the profile already has a PIN or the account has no kids profile (the normal
    /// PIN route, for account admins, is the way then).
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, Guid profileId, string? pin, Guid? callerProfileId, bool callerIsAccountAdmin, CancellationToken cancellationToken = default)
    {
        if (pin is null)
        {
            return PinErrors.Invalid;
        }

        if (callerProfileId is { } held && held != profileId && !callerIsAccountAdmin)
        {
            return PinErrors.FirstNotAllowed;
        }

        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (account?.Profiles.FirstOrDefault(each => each.Id == profileId) is not { } profile)
        {
            return ProfileErrors.NotFound(profileId);
        }

        if (profile.PinHash is not null || !account.RequiresPins)
        {
            return PinErrors.AlreadySet;
        }

        if (PinPolicy.Validate(pin) is { IsFailure: true } invalid)
        {
            return invalid;
        }

        // Written only while the PIN is still empty: of two requests at once the second changes nothing.
        var hashed = hasher.Hash(pin, profile.PinKey);
        if (!await accounts.SetFirstPinAsync(accountId, profileId, hashed.PinHash, hashed.PinKey, time.GetUtcNow(), cancellationToken).ConfigureAwait(false))
        {
            return PinErrors.AlreadySet;
        }

        attempts.Reset(profileId);
        await signIns.DetachAsync(profileId, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
