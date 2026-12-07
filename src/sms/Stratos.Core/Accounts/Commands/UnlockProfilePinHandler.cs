// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Results;

namespace Stratos.Core.Accounts.Commands;

/// <summary>
/// Ends a PIN lock at once, for an account admin who proves it with the account's password (DECISIONS.md D-16).
/// The PIN itself stays; <see cref="SetProfilePinHandler"/> changes it.
/// </summary>
/// <param name="accounts">Loads the account.</param>
/// <param name="hasher">Checks the account's password.</param>
/// <param name="attempts">Holds the lock.</param>
public sealed class UnlockProfilePinHandler(IAccountRepository accounts, IPasswordHasher hasher, PinAttempts attempts)
{
    /// <summary>Unlocks PIN entry for a profile.</summary>
    /// <param name="accountId">The identifier of the caller's account.</param>
    /// <param name="profileId">The identifier of the profile, which must belong to that account.</param>
    /// <param name="password">The account's password.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="AuthErrors.InvalidCredentials"/> for a wrong password or an unknown account, or
    /// <see cref="ProfileErrors.NotFound"/> for a profile that is not in the account.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, Guid profileId, string? password, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        var proven = password is { Length: > 0 and <= PasswordPolicy.MaxLength }
            && hasher.Verify(password, account?.PasswordHash) != PasswordCheck.Failed;
        if (account is null || !proven)
        {
            return AuthErrors.InvalidCredentials;
        }

        if (account.Profiles.All(each => each.Id != profileId))
        {
            return ProfileErrors.NotFound(profileId);
        }

        attempts.Reset(profileId);
        return Result.Success();
    }
}
