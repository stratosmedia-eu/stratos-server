// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Accounts;

/// <summary>Loads and saves <see cref="Account"/> aggregates (an account with its profiles). Write side only.</summary>
public interface IAccountRepository
{
    /// <summary>Loads one account with its profiles.</summary>
    /// <param name="id">The identifier of the account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The account, or <c>null</c> when none has this identifier.</returns>
    Task<Account?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Loads the account that signs in with an e-mail address.</summary>
    /// <param name="email">The e-mail address. Case does not matter.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The account with its profiles, or <c>null</c> when none uses this address.</returns>
    Task<Account?> GetByEmailAsync(string email, CancellationToken cancellationToken = default);

    /// <summary>Loads the account a profile belongs to.</summary>
    /// <param name="profileId">The identifier of the profile.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The account with all its profiles, or <c>null</c> when no profile has this identifier.</returns>
    Task<Account?> GetByProfileIdAsync(Guid profileId, CancellationToken cancellationToken = default);

    /// <summary>Counts the accounts that manage the server.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The number of server-admin accounts.</returns>
    Task<int> CountServerAdminsAsync(CancellationToken cancellationToken = default);

    /// <summary>Stores a new account and its profiles.</summary>
    /// <param name="account">The account to store.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="AccountErrors.EmailTaken"/>.</returns>
    Task<Result> AddAsync(Account account, CancellationToken cancellationToken = default);

    /// <summary>Replaces a stored account and its profiles with the given state.</summary>
    /// <param name="account">The new state. Its identifier selects the account to replace.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>Success, or <see cref="AccountErrors.NotFound"/> or <see cref="AccountErrors.EmailTaken"/>.</returns>
    Task<Result> UpdateAsync(Account account, CancellationToken cancellationToken = default);

    /// <summary>
    /// Moves the owner role from one account to another in one transaction, so that the server has exactly one owner at
    /// every moment.
    /// </summary>
    /// <param name="fromAccountId">The current owner.</param>
    /// <param name="toAccountId">The account that becomes the owner.</param>
    /// <param name="changedAt">When the transfer happens.</param>
    /// <param name="cancellationToken">Token to cancel the call.</param>
    /// <returns><see langword="true"/> when the role moved; <see langword="false"/> when <paramref name="fromAccountId"/> was no longer the owner or <paramref name="toAccountId"/> does not exist.</returns>
    Task<bool> TransferOwnershipAsync(Guid fromAccountId, Guid toAccountId, DateTimeOffset changedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Makes a server admin the owner when the server has none (recovery from the command line, SSM-08.3). Does nothing
    /// when an owner exists.
    /// </summary>
    /// <param name="accountId">The server-admin account.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <param name="cancellationToken">Token to cancel the call.</param>
    /// <returns><see langword="true"/> when the account became the owner.</returns>
    Task<bool> SetOwnerIfNoneAsync(Guid accountId, DateTimeOffset changedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Stores the first PIN of a profile, only while the profile still has none (PROF-12): of two requests at once, the
    /// second changes nothing, so a first PIN can never overwrite another.
    /// </summary>
    /// <param name="accountId">The account the profile must belong to.</param>
    /// <param name="profileId">The profile.</param>
    /// <param name="pinHash">The PIN's hash.</param>
    /// <param name="pinKey">The PIN's key.</param>
    /// <param name="changedAt">When the change happens.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when the PIN was stored; <c>false</c> when the profile has a PIN already or is not in this account.</returns>
    Task<bool> SetFirstPinAsync(Guid accountId, Guid profileId, string pinHash, string pinKey, DateTimeOffset changedAt, CancellationToken cancellationToken = default);

    /// <summary>Deletes an account, its profiles, and everything that belongs to them.</summary>
    /// <param name="id">The identifier of the account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when an account was deleted; <c>false</c> when none had this identifier, or when it is the owner, whose row is never deleted here.</returns>
    Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default);
}
