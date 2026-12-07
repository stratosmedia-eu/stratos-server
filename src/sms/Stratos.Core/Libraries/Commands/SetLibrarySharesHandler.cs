// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Results;

namespace Stratos.Core.Libraries.Commands;

/// <summary>
/// Changes who a home-video library is shared with (HOMEVID-01.2). Only an admin of the owning account may, and only a
/// home-video library is shared this way: the others follow the server admin's library access (D-14, D-16).
/// </summary>
/// <param name="libraries">Reads the library.</param>
/// <param name="accounts">Checks that the accounts exist.</param>
/// <param name="shares">Stores the shares.</param>
public sealed class SetLibrarySharesHandler(ILibraryRepository libraries, IAccountRepository accounts, ILibraryShareStore shares)
{
    /// <summary>The most accounts one library is shared with.</summary>
    public const int MaxShares = 1000;

    /// <summary>Replaces the accounts a home-video library is shared with.</summary>
    /// <param name="libraryId">The library.</param>
    /// <param name="accountIds">The accounts to share with; the owner may be listed and is left out. Empty: private.</param>
    /// <param name="callerAccountId">The account of the caller, an account admin.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success; <see cref="LibraryErrors.NotFound"/> also for a library that is not home videos or that the caller's
    /// account does not own (so the answer says nothing of other accounts' libraries); <see cref="LibraryErrors.TooManyShares"/>; or
    /// <see cref="LibraryErrors.ShareAccountNotFound"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="accountIds"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid libraryId, IReadOnlyCollection<Guid> accountIds, Guid callerAccountId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(accountIds);
        var library = await libraries.GetByIdAsync(libraryId, cancellationToken).ConfigureAwait(false);
        if (library is null || library.OwnerAccountId != callerAccountId)
        {
            return LibraryErrors.NotFound(libraryId);
        }

        Guid[] others = [.. accountIds.Distinct().Where(accountId => accountId != callerAccountId)];
        if (others.Length > MaxShares)
        {
            return LibraryErrors.TooManyShares;
        }

        foreach (var accountId in others)
        {
            if (await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false) is null)
            {
                return LibraryErrors.ShareAccountNotFound;
            }
        }

        await shares.ReplaceAsync(libraryId, others, cancellationToken).ConfigureAwait(false);
        return Result.Success();
    }
}
