// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Auth.SignIns.Commands;

/// <summary>Ends the caller's own sign-in: its refresh tokens stop working, and its access tokens at once (DECISIONS.md D-16).</summary>
/// <param name="store">Ends the sign-in.</param>
/// <param name="revoked">Makes its access tokens stop working before they expire.</param>
/// <param name="time">The clock.</param>
public sealed class SignOutHandler(ISignInStore store, RevokedSignIns revoked, TimeProvider time)
{
    /// <summary>Ends the sign-in. Doing it twice is not an error.</summary>
    /// <param name="accountId">The signed-in account.</param>
    /// <param name="signInId">The sign-in of the caller's access token.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="AuthErrors.InvalidToken"/> when the sign-in belongs to another account.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, Guid signInId, CancellationToken cancellationToken = default)
    {
        if (await store.GetAsync(signInId, cancellationToken).ConfigureAwait(false) is { } signIn && signIn.AccountId != accountId)
        {
            return AuthErrors.InvalidToken;
        }

        await store.RevokeAsync(signInId, time.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        revoked.Add(signInId);
        return Result.Success();
    }
}
