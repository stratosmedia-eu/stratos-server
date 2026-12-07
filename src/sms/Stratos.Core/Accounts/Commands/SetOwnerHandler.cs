// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Accounts.Commands;

/// <summary>
/// Recovery for a server that has no owner (SSM-08.3; a restored backup, a hand-edited database): from the command line on
/// the server's machine, a server admin becomes the owner. Refuses when an owner exists, so it can never take the role away.
/// </summary>
/// <param name="accounts">The accounts.</param>
/// <param name="time">The clock.</param>
public sealed class SetOwnerHandler(IAccountRepository accounts, TimeProvider time)
{
    /// <summary>Makes the account the owner when the server has none.</summary>
    /// <param name="email">The e-mail address of a server-admin account.</param>
    /// <param name="cancellationToken">Token to cancel the call.</param>
    /// <returns>The account's identifier, or <see cref="AccountErrors.OwnerNotSettable"/>, or <see cref="AccountErrors.NotFound(Guid)"/> style not-found when no account has the address.</returns>
    public async Task<Result<Guid>> HandleAsync(string email, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(email);
        var account = await accounts.GetByEmailAsync(email, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return AccountErrors.NotFound(Guid.Empty);
        }

        return await accounts.SetOwnerIfNoneAsync(account.Id, time.GetUtcNow(), cancellationToken).ConfigureAwait(false)
            ? account.Id
            : AccountErrors.OwnerNotSettable;
    }
}
