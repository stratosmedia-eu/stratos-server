// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Auth.SignIns.Commands;

/// <summary>
/// Makes a profile the one a device starts in (PROF-11, GAPS #126): checks the PIN once and gives the device a start token
/// bound to its sign-in and that profile, which it keeps in place of the PIN.
/// </summary>
/// <param name="accounts">Finds the profile in the account.</param>
/// <param name="tokens">Stores the token's hash on the sign-in.</param>
/// <param name="pins">Checks the PIN with its lock.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// The profile is read again after the token is stored, as in <see cref="SwitchProfileHandler"/>: when its PIN or its
/// account-admin right changed, or it was deleted, meanwhile, the change's clean-up may have run before the token was
/// stored, so the token is removed again and the request refused.
/// </remarks>
public sealed class IssueStartProfileTokenHandler(IAccountRepository accounts, IStartProfileTokenStore tokens, VerifyProfilePinHandler pins, TimeProvider time)
{
    /// <summary>Issues the start token.</summary>
    /// <param name="accountId">The signed-in account.</param>
    /// <param name="signInId">The caller's sign-in, which the token is bound to.</param>
    /// <param name="request">The profile and its PIN.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The token as the device keeps it, or <see cref="ProfileErrors.NotFound"/> (also for a profile of another account),
    /// <see cref="PinErrors.Incorrect"/> (also when the PIN or the profile's right changed meanwhile), <see cref="PinErrors.Locked"/>,
    /// <see cref="PinErrors.Required"/> (the profile has no PIN and the account has a kids profile), or
    /// <see cref="AuthErrors.InvalidToken"/> when the sign-in ended meanwhile.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<string>> HandleAsync(Guid accountId, Guid signInId, StartProfileRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var accountBefore = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        var before = accountBefore?.Profiles.FirstOrDefault(each => each.Id == request.ProfileId);
        if (before is { PinHash: null } && accountBefore is { RequiresPins: true })
        {
            return PinErrors.Required;
        }

        var pin = await pins.HandleAsync(accountId, request.ProfileId, request.Pin, cancellationToken).ConfigureAwait(false);
        if (pin.IsFailure)
        {
            return pin.Error;
        }

        if (before is null)
        {
            return ProfileErrors.NotFound(request.ProfileId);
        }

        var (token, hash) = RefreshTokenSecret.New();
        if (!await tokens.SetAsync(new StartProfileToken(signInId, before.Id, hash, StartProfileToken.StampOf(before), time.GetUtcNow()), cancellationToken).ConfigureAwait(false))
        {
            return AuthErrors.InvalidToken;
        }

        var after = (await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false))?.Profiles.FirstOrDefault(each => each.Id == before.Id);
        if (after is null || after.PinHash != before.PinHash || after.IsAccountAdmin != before.IsAccountAdmin)
        {
            await tokens.DeleteAsync(signInId, cancellationToken).ConfigureAwait(false);
            return after is null ? ProfileErrors.NotFound(request.ProfileId) : PinErrors.Incorrect;
        }

        return token;
    }
}
