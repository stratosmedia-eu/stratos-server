// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Auth.SignIns.Commands;

/// <summary>
/// Chooses the profile on a signed-in device, with its PIN where it has one (AUTH-04.4, DECISIONS.md D-16). The sign-in
/// remembers the choice, so a refresh keeps the profile.
/// </summary>
/// <param name="accounts">Finds the profile in the account.</param>
/// <param name="store">Records the choice on the sign-in.</param>
/// <param name="pins">Checks the PIN with its lock.</param>
/// <param name="profileSignIns">Takes the profile away again when it changed while it was being chosen.</param>
/// <param name="startTokens">Finds the sign-in's start token, which may stand in for the PIN (GAPS #126).</param>
/// <param name="attempts">Holds the PIN lock, which a start token respects as the PIN does.</param>
/// <remarks>
/// The profile is read again after the choice is stored: when its PIN or its account-admin right changed, or it was
/// deleted, in the meantime (SEC-R4, M1), the change's detach may have run before this choice was stored, so the
/// profile is detached once more and the choice is refused. The device then chooses again, with the new PIN.
/// A start token passes the PIN step only for the sign-in and the profile it was issued for; any other is answered as a
/// wrong PIN but does not count toward the PIN lock (it is no PIN guess, and 256 random bits cannot be guessed). While PIN
/// entry is locked a start token is refused as locked too, as the PIN that devices kept before was.
/// </remarks>
public sealed class SwitchProfileHandler(IAccountRepository accounts, ISignInStore store, VerifyProfilePinHandler pins, ProfileSignIns profileSignIns, IStartProfileTokenStore startTokens, PinAttempts attempts)
{
    /// <summary>Chooses the profile.</summary>
    /// <param name="accountId">The signed-in account.</param>
    /// <param name="signInId">The caller's sign-in.</param>
    /// <param name="request">The profile and its PIN or start token.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The choice, or <see cref="ProfileErrors.NotFound"/> (also for a profile of another account),
    /// <see cref="PinErrors.Incorrect"/> (also when the PIN or the profile's right changed while it was chosen), <see cref="PinErrors.Locked"/>, <see cref="PinErrors.Required"/> (the profile has no PIN and the account has a kids profile), or <see cref="AuthErrors.InvalidToken"/> when the
    /// sign-in ended meanwhile.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<ProfileChoice>> HandleAsync(Guid accountId, Guid signInId, SwitchProfileRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // Read before the PIN check: what the choice is based on.
        var accountBefore = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        var before = accountBefore?.Profiles.FirstOrDefault(each => each.Id == request.ProfileId);

        // PROF-12: with a kids profile in the account every profile needs a PIN; one without it is not opened until it has one.
        if (before is { PinHash: null } && accountBefore is { RequiresPins: true })
        {
            return PinErrors.Required;
        }

        if (request.StartToken is { } startToken)
        {
            if (before is null)
            {
                return ProfileErrors.NotFound(request.ProfileId);
            }

            if (attempts.IsLocked(before.Id))
            {
                return PinErrors.Locked;
            }

            if (!await IsStartTokenAsync(signInId, before, startToken, cancellationToken).ConfigureAwait(false))
            {
                return PinErrors.Incorrect;
            }
        }
        else
        {
            var pin = await pins.HandleAsync(accountId, request.ProfileId, request.Pin, cancellationToken).ConfigureAwait(false);
            if (pin.IsFailure)
            {
                return pin.Error;
            }
        }

        if (await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false) is not { } account
            || account.Profiles.FirstOrDefault(each => each.Id == request.ProfileId) is not { } profile)
        {
            return ProfileErrors.NotFound(request.ProfileId);
        }

        if (!await store.SetProfileAsync(signInId, profile.Id, cancellationToken).ConfigureAwait(false))
        {
            return AuthErrors.InvalidToken;
        }

        var after = (await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false))?.Profiles.FirstOrDefault(each => each.Id == profile.Id);
        if (before is null || after is null || after.PinHash != before.PinHash || after.IsAccountAdmin != before.IsAccountAdmin)
        {
            await profileSignIns.DetachAsync(profile.Id, cancellationToken).ConfigureAwait(false);
            return after is null ? ProfileErrors.NotFound(request.ProfileId) : PinErrors.Incorrect;
        }

        return new ProfileChoice(account.Id, profile.Id, ProfileRoles.For(account.IsServerAdmin, profile.IsAccountAdmin), signInId);
    }

    // The stamp ties the token to the profile's PIN and right as read before the choice: a token issued under an older PIN
    // fails even when it is shown in the moment between the PIN change and the removal of the profile's tokens.
    private async Task<bool> IsStartTokenAsync(Guid signInId, Profile profile, string startToken, CancellationToken cancellationToken)
    {
        if (startToken.Length > RefreshTokenSecret.MaxLength
            || await startTokens.FindAsync(signInId, cancellationToken).ConfigureAwait(false) is not { } stored
            || stored.ProfileId != profile.Id)
        {
            return false;
        }

        return CryptographicOperations.FixedTimeEquals(RefreshTokenSecret.Hash(startToken), stored.TokenHash)
            & CryptographicOperations.FixedTimeEquals(StartProfileToken.StampOf(profile), stored.ProfileStamp);
    }
}
