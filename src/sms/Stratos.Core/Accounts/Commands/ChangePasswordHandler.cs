// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Changes the password of the signed-in account, which has to know the current one (DECISIONS.md D-16).</summary>
/// <param name="accounts">Loads and stores the account.</param>
/// <param name="policy">The rules for a new password.</param>
/// <param name="hasher">Checks the current password and hashes the new one.</param>
/// <param name="signIns">Ends the account's other sign-ins after the change.</param>
/// <param name="revoked">Makes their access tokens stop at once.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// A changed password ends every other sign-in of the account (someone who knew the old one may be signed in); the
/// caller's own sign-in stays.
/// </remarks>
public sealed class ChangePasswordHandler(IAccountRepository accounts, PasswordPolicy policy, IPasswordHasher hasher, ISignInStore signIns, RevokedSignIns revoked, TimeProvider time)
{
    /// <summary>Replaces the account's password.</summary>
    /// <param name="accountId">The identifier of the signed-in account.</param>
    /// <param name="request">The current and the new password.</param>
    /// <param name="keepSignInId">The caller's own sign-in, which stays; <c>null</c> ends them all.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="AuthErrors.InvalidCredentials"/> when the current password is wrong or the account is
    /// gone (the answer does not tell which), or a <see cref="PasswordErrors"/> error for the new password.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, ChangePasswordRequest request, Guid? keepSignInId = null, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        // The current password is checked first, and for a missing account too: a caller who does not know it
        // learns nothing, not even whether the new password would pass the policy.
        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        var current = request.CurrentPassword is { Length: > 0 and <= PasswordPolicy.MaxLength }
            ? hasher.Verify(request.CurrentPassword, account?.PasswordHash)
            : PasswordCheck.Failed;
        if (account is null || current == PasswordCheck.Failed)
        {
            return AuthErrors.InvalidCredentials;
        }

        var valid = policy.Validate(request.NewPassword);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var now = time.GetUtcNow();
        var changed = account.WithPasswordHash(hasher.Hash(request.NewPassword), now);
        var stored = await accounts.UpdateAsync(changed, cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.Error.Kind == ErrorKind.NotFound ? AuthErrors.InvalidCredentials : stored;
        }

        foreach (var ended in await signIns.RevokeAllAsync(accountId, keepSignInId, now, cancellationToken).ConfigureAwait(false))
        {
            revoked.Add(ended);
        }

        return stored;
    }
}
