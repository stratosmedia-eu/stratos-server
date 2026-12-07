// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Net;
using Stratos.Core.Results;

namespace Stratos.Core.Auth.SignIns.Commands;

/// <summary>
/// Checks the opaque token a Jellyfin app sends with each request (AUTH-04.8), and extends its sign-in while it is used.
/// </summary>
/// <param name="store">Finds the token and extends the sign-in.</param>
/// <param name="accounts">Reads the profile behind the sign-in.</param>
/// <param name="revoked">Ended sign-ins.</param>
/// <param name="remote">Who may use the server from outside the home network (NET1-04).</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// Only a token of a compatible sign-in passes: a native refresh token is refused here, as a compatible token is
/// refused by the native API (it is not a JWT). Uses are written at most once per
/// <see cref="SignInLifetimes.CompatTouchInterval"/>, so a browsing app does not write on every request.
/// </remarks>
public sealed class CompatTokenValidator(ISignInStore store, IAccountRepository accounts, RevokedSignIns revoked, RemoteSignInOptions remote, TimeProvider time)
{
    /// <summary>Checks a token.</summary>
    /// <param name="token">The token as the app sent it.</param>
    /// <param name="caller">Where the caller is. The token of an account without remote sign-in does not work from
    /// outside the home network (<see cref="AuthErrors.InvalidToken"/>), but works again at home.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Who the token belongs to, or <see cref="AuthErrors.InvalidToken"/> or <see cref="AuthErrors.TokenExpired"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<CompatGrant>> ValidateAsync(string? token, CallerOrigin caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(caller);

        if (token is not { Length: > 0 and <= RefreshTokenSecret.MaxLength }
            || await store.FindAsync(RefreshTokenSecret.Hash(token), cancellationToken).ConfigureAwait(false) is not { } found)
        {
            return AuthErrors.InvalidToken;
        }

        var (stored, signIn) = found;
        var now = time.GetUtcNow();
        // A compatible token is never rotated; a rotated one came from somewhere else and is refused (SEC-R4, H1).
        if (signIn.Kind != SignInKind.Compat || signIn.RevokedAt is not null || stored.RevokedAt is not null || stored.RotatedAt is not null || revoked.Contains(signIn.Id))
        {
            return AuthErrors.InvalidToken;
        }

        if (now >= signIn.ExpiresAt)
        {
            return AuthErrors.TokenExpired;
        }

        if (await accounts.GetByIdAsync(signIn.AccountId, cancellationToken).ConfigureAwait(false) is not { } account
            || account.Profiles.FirstOrDefault(each => each.Id == signIn.ProfileId) is not { } profile
            || !remote.Allows(account, caller))
        {
            return AuthErrors.InvalidToken;
        }

        if (now - signIn.LastUsedAt >= SignInLifetimes.CompatTouchInterval)
        {
            await store.ExtendAsync(signIn.Id, now, now + SignInLifetimes.CompatSliding, cancellationToken).ConfigureAwait(false);
        }

        return new CompatGrant(account.Id, profile.Id, profile.Name, ProfileRoles.For(account.IsServerAdmin, profile.IsAccountAdmin), signIn.Id);
    }
}
