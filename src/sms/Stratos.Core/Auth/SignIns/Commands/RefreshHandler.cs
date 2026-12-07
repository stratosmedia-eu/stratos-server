// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Ids;
using Stratos.Core.Net;
using Stratos.Core.Results;

namespace Stratos.Core.Auth.SignIns.Commands;

/// <summary>
/// Exchanges a refresh token for a new one (rotation), with the grace window and reuse detection of DECISIONS.md D-16.
/// </summary>
/// <param name="store">Finds and rotates the token.</param>
/// <param name="accounts">Reads the account for the role.</param>
/// <param name="revoked">Learns about sign-ins ended because a token was used twice.</param>
/// <param name="remote">Who may use the server from outside the home network (NET1-04).</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// <list type="bullet">
/// <item><description>A token used for the first time gets a successor and is marked rotated.</description></item>
/// <item><description>
/// A rotated token shown again within <see cref="SignInLifetimes.RotationGrace"/> gets a fresh successor (the client
/// lost the answer and retries, or sent the request twice); the successor it got before stays valid.
/// </description></item>
/// <item><description>A rotated token shown again later means it was copied: the whole sign-in ends.</description></item>
/// </list>
/// The successor never outlives the sign-in's absolute end. Only a native sign-in's token is exchanged: the token of a
/// Jellyfin-compatible sign-in is refused, unchanged.
/// </remarks>
public sealed class RefreshHandler(ISignInStore store, IAccountRepository accounts, RevokedSignIns revoked, RemoteSignInOptions remote, IIdGenerator ids, TimeProvider time)
{
    /// <summary>Exchanges the token.</summary>
    /// <param name="refreshToken">The refresh token the client sent, or <c>null</c>.</param>
    /// <param name="caller">Where the caller is. A remote caller of an account without remote sign-in gets
    /// <see cref="AuthErrors.InvalidToken"/>, and the token stays as it was, so it works again at home.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The grant with the new refresh token, or <see cref="AuthErrors.InvalidToken"/> or <see cref="AuthErrors.TokenExpired"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<SignInGrant>> HandleAsync(string? refreshToken, CallerOrigin caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(caller);

        if (refreshToken is not { Length: > 0 and <= RefreshTokenSecret.MaxLength })
        {
            return AuthErrors.InvalidToken;
        }

        var hash = RefreshTokenSecret.Hash(refreshToken);

        // Two rounds at most: a request that loses the race for the rotation to its own twin is a retry, and is
        // treated as one in the second round.
        for (var round = 0; round < 2; round++)
        {
            if (await store.FindAsync(hash, cancellationToken).ConfigureAwait(false) is not { } found)
            {
                return AuthErrors.InvalidToken;
            }

            var (token, signIn) = found;
            var now = time.GetUtcNow();

            // Only a native sign-in's token is a refresh token. A Jellyfin-compatible token lives in the same table but
            // must never become a native access token (SEC-R4, H1), and is left as it was.
            if (signIn.Kind != SignInKind.Native || signIn.RevokedAt is not null || token.RevokedAt is not null)
            {
                return AuthErrors.InvalidToken;
            }

            if (now >= token.ExpiresAt || now >= signIn.ExpiresAt)
            {
                return AuthErrors.TokenExpired;
            }

            // Checked before the rotation: a refused token must not count as used.
            // The account is gone only if it was deleted a moment ago (its sign-ins go with it).
            if (await accounts.GetByIdAsync(signIn.AccountId, cancellationToken).ConfigureAwait(false) is not { } account
                || !remote.Allows(account, caller))
            {
                return AuthErrors.InvalidToken;
            }

            var (successorToken, successorHash) = RefreshTokenSecret.New();
            var expiresAt = Min(now + SignInLifetimes.RefreshToken, signIn.ExpiresAt);
            var successor = new RefreshToken(ids.NewId(), signIn.Id, signIn.AccountId, successorHash, now, expiresAt);

            bool stored;
            if (token.RotatedAt is null)
            {
                stored = await store.RotateAsync(token.Id, successor, cancellationToken).ConfigureAwait(false);
                if (!stored)
                {
                    continue;
                }
            }
            else if (now - token.RotatedAt.Value <= SignInLifetimes.RotationGrace)
            {
                stored = await store.ReissueAsync(token.Id, successor, cancellationToken).ConfigureAwait(false);
                if (!stored)
                {
                    return AuthErrors.InvalidToken;
                }
            }
            else
            {
                await store.RevokeAsync(signIn.Id, now, cancellationToken).ConfigureAwait(false);
                revoked.Add(signIn.Id);
                return AuthErrors.InvalidToken;
            }

            // The profile as stored now, not as read before the rotation: a detach in between (a new PIN, a deleted or
            // demoted profile, SEC-R4 M1) must not be undone by this grant.
            var current = await store.GetAsync(signIn.Id, cancellationToken).ConfigureAwait(false) ?? signIn;
            return Grant(account, signIn with { ProfileId = current.ProfileId }, successorToken, expiresAt);
        }

        return AuthErrors.InvalidToken;
    }

    private static DateTimeOffset Min(DateTimeOffset a, DateTimeOffset b) => a < b ? a : b;

    private static SignInGrant Grant(Account account, SignIn signIn, string token, DateTimeOffset expiresAt)
    {
        var profile = signIn.ProfileId is { } id ? account.Profiles.FirstOrDefault(each => each.Id == id) : null;

        // A profile without a PIN in an account that requires PINs (PROF-12) is not opened by a refresh either.
        if (profile is { PinHash: null } && account.RequiresPins)
        {
            profile = null;
        }

        return new SignInGrant(account.Id, profile?.Id, ProfileRoles.For(account.IsServerAdmin, profile?.IsAccountAdmin ?? false), signIn.Id, token, expiresAt);
    }
}
