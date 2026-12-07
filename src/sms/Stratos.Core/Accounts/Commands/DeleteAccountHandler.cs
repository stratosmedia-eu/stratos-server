// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth.SignIns;
using Stratos.Core.Events;
using Stratos.Core.Results;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Deletes an account with its profiles and everything that belongs to them, for a server admin.</summary>
/// <param name="accounts">Loads and deletes the account.</param>
/// <param name="signIns">Ends the account's sign-ins first.</param>
/// <param name="revoked">Makes their access tokens stop at once.</param>
/// <param name="time">The clock.</param>
/// <param name="events">Publishes <see cref="AccountAccessChanged"/>, so the account's open hub connections end (GAPS #66).</param>
/// <remarks>The server always keeps an account that manages it: the last server-admin account cannot be deleted.</remarks>
public sealed class DeleteAccountHandler(IAccountRepository accounts, ISignInStore signIns, RevokedSignIns revoked, TimeProvider time, IEventPublisher events)
{
    /// <summary>Deletes the account.</summary>
    /// <param name="accountId">The identifier of the account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="AccountErrors.NotFound"/> or <see cref="AccountErrors.LastServerAdmin"/>.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, CancellationToken cancellationToken = default)
    {
        var account = await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false);
        if (account is null)
        {
            return AccountErrors.NotFound(accountId);
        }

        if (account.IsOwner)
        {
            return AccountErrors.OwnerLocked;
        }

        if (account.IsServerAdmin && await accounts.CountServerAdminsAsync(cancellationToken).ConfigureAwait(false) <= 1)
        {
            return AccountErrors.LastServerAdmin;
        }

        // The rows of the sign-ins go with the account; their access tokens would live on for up to 15 minutes.
        foreach (var ended in await signIns.RevokeAllAsync(accountId, null, time.GetUtcNow(), cancellationToken).ConfigureAwait(false))
        {
            revoked.Add(ended);
        }

        if (await accounts.DeleteAsync(accountId, cancellationToken).ConfigureAwait(false))
        {
            await events.PublishAsync(new AccountAccessChanged(accountId, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
            return Result.Success();
        }

        // Nothing was deleted: the account is gone, or it became the owner since it was read.
        return await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false) is { IsOwner: true }
            ? AccountErrors.OwnerLocked
            : AccountErrors.NotFound(accountId);
    }
}
