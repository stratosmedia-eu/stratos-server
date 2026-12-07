// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Results;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Checks the PIN someone typed to switch to a profile on a signed-in device (DECISIONS.md D-16).</summary>
/// <param name="accounts">Loads the account.</param>
/// <param name="hasher">Checks the PIN.</param>
/// <param name="attempts">Counts wrong PINs and holds the lock.</param>
public sealed class VerifyProfilePinHandler(IAccountRepository accounts, IPinHasher hasher, PinAttempts attempts)
{
    /// <summary>Checks the PIN of a profile.</summary>
    /// <param name="accountId">The identifier of the signed-in account.</param>
    /// <param name="profileId">The identifier of the profile, which must belong to that account.</param>
    /// <param name="pin">The PIN as typed, or <c>null</c> when none was given.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success when the profile has no PIN or the PIN is right; otherwise <see cref="ProfileErrors.NotFound"/> (also
    /// for a profile of another account), <see cref="PinErrors.Locked"/> while PIN entry is locked (the PIN is not
    /// even looked at then), or <see cref="PinErrors.Incorrect"/>. The fifth wrong PIN in a row answers
    /// <see cref="PinErrors.Locked"/>.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, Guid profileId, string? pin, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        var profile = account?.Profiles.FirstOrDefault(each => each.Id == profileId);
        if (profile is null)
        {
            return ProfileErrors.NotFound(profileId);
        }

        if (profile.PinHash is not { } pinHash || profile.PinKey is not { } pinKey)
        {
            return Result.Success();
        }

        if (attempts.IsLocked(profileId))
        {
            return PinErrors.Locked;
        }

        // Only something that can be a PIN is hashed: a megabyte of text costs nothing here.
        if (pin is not null && PinPolicy.Validate(pin).IsSuccess && hasher.Verify(pin, pinHash, pinKey))
        {
            attempts.Reset(profileId);
            return Result.Success();
        }

        return attempts.RecordFailure(profileId) ? PinErrors.Locked : PinErrors.Incorrect;
    }
}
