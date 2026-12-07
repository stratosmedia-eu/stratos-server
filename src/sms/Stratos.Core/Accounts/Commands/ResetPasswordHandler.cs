// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Results;

namespace Stratos.Core.Accounts.Commands;

/// <summary>
/// Replaces the password of an account without knowing the current one, for the server's admin command line (ADM-01). It is
/// not reachable over HTTP: whoever can run it has the server's data directory.
/// </summary>
/// <param name="accounts">Loads and stores the account.</param>
/// <param name="policy">The rules for a new password.</param>
/// <param name="hasher">Hashes the new password.</param>
/// <param name="signIns">Ends all sign-ins of the account.</param>
/// <param name="revoked">Makes their access tokens stop at once, in the process that runs this.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// Every sign-in of the account ends, so a refresh token that someone else holds stops working. An access token that was
/// already issued lives until it expires (15 minutes), because a command-line process cannot reach the memory of the
/// running server.
/// </remarks>
public sealed class ResetPasswordHandler(IAccountRepository accounts, PasswordPolicy policy, IPasswordHasher hasher, ISignInStore signIns, RevokedSignIns revoked, TimeProvider time)
{
    /// <summary>Replaces the account's password.</summary>
    /// <param name="email">The e-mail address of the account.</param>
    /// <param name="newPassword">The new password.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The identifier of the account, or <see cref="AccountErrors.NotFound(Guid)"/> (with an empty identifier) when no
    /// account has the address, or a <see cref="PasswordErrors"/> error for the new password.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<Guid>> HandleAsync(string email, string newPassword, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetByEmailAsync(email ?? string.Empty, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return AccountErrors.NotFound(Guid.Empty);
        }

        var valid = policy.Validate(newPassword);
        if (valid.IsFailure)
        {
            return valid.Error;
        }

        var now = time.GetUtcNow();
        var stored = await accounts.UpdateAsync(account.WithPasswordHash(hasher.Hash(newPassword), now), cancellationToken).ConfigureAwait(false);
        if (stored.IsFailure)
        {
            return stored.Error;
        }

        foreach (var ended in await signIns.RevokeAllAsync(account.Id, null, now, cancellationToken).ConfigureAwait(false))
        {
            revoked.Add(ended);
        }

        return account.Id;
    }
}
