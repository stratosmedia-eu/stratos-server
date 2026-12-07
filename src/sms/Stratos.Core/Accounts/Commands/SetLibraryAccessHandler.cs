// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Events;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Accounts.Commands;

/// <summary>Sets which libraries an account may see, for the server admin (the hard boundary of DECISIONS.md D-13).</summary>
/// <param name="accounts">Loads and stores the account.</param>
/// <param name="access">Keeps the chosen libraries.</param>
/// <param name="libraries">Checks that the chosen libraries exist.</param>
/// <param name="time">The clock.</param>
/// <param name="events">Publishes <see cref="AccountAccessChanged"/>, so the account's open hub connections end (GAPS #66).</param>
public sealed class SetLibraryAccessHandler(IAccountRepository accounts, ILibraryAccessStore access, ILibraryRepository libraries, TimeProvider time, IEventPublisher events)
{
    /// <summary>Sets the account's library access.</summary>
    /// <param name="accountId">The account.</param>
    /// <param name="request">Every library, or the chosen ones.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="AccountErrors.NotFound"/> or <see cref="LibraryErrors.NotFound"/> for a library that does not exist.</returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, SetLibraryAccessRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false) is not { } account)
        {
            return AccountErrors.NotFound(accountId);
        }

        Guid[] chosen = request.AllLibraries ? [] : [.. (request.LibraryIds ?? []).Distinct()];
        foreach (var libraryId in chosen)
        {
            if (await libraries.GetByIdAsync(libraryId, cancellationToken).ConfigureAwait(false) is null)
            {
                return LibraryErrors.NotFound(libraryId);
            }
        }

        // The list goes first: an account that loses "all" never sees a moment with every library and no list.
        await access.ReplaceAsync(accountId, chosen, cancellationToken).ConfigureAwait(false);
        var stored = await accounts.UpdateAsync(account.WithAllLibraries(request.AllLibraries, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        if (stored.IsSuccess)
        {
            await events.PublishAsync(new AccountAccessChanged(accountId, time.GetUtcNow()), cancellationToken).ConfigureAwait(false);
        }

        return stored;
    }
}
