// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Results;

namespace Stratos.Core.Tests.Accounts.Commands;

/// <summary>An account repository that keeps its accounts in a dictionary, with the answers of the real ones.</summary>
internal sealed class InMemoryAccountRepository : IAccountRepository
{
    private readonly Dictionary<Guid, Account> _accounts = [];

    /// <summary>Gets how often an account was written.</summary>
    public int Writes { get; private set; }

    /// <summary>Gets the stored accounts.</summary>
    public IReadOnlyCollection<Account> All => _accounts.Values;

    /// <inheritdoc/>
    public Task<Account?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(_accounts.GetValueOrDefault(id));

    /// <inheritdoc/>
    public Task<Account?> GetByEmailAsync(string email, CancellationToken cancellationToken = default) =>
        Task.FromResult(_accounts.Values.FirstOrDefault(account => string.Equals(account.Email, email.Trim(), StringComparison.OrdinalIgnoreCase)));

    /// <inheritdoc/>
    public Task<Account?> GetByProfileIdAsync(Guid profileId, CancellationToken cancellationToken = default) =>
        Task.FromResult(_accounts.Values.FirstOrDefault(account => account.Profiles.Any(profile => profile.Id == profileId)));

    /// <inheritdoc/>
    public Task<int> CountServerAdminsAsync(CancellationToken cancellationToken = default) =>
        Task.FromResult(_accounts.Values.Count(account => account.IsServerAdmin));

    /// <inheritdoc/>
    public Task<Result> AddAsync(Account account, CancellationToken cancellationToken = default)
    {
        if (_accounts.Values.Any(other => other.Email == account.Email))
        {
            return Task.FromResult(Result.Failure(AccountErrors.EmailTaken));
        }

        Writes++;
        _accounts.Add(account.Id, account);
        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc/>
    public Task<Result> UpdateAsync(Account account, CancellationToken cancellationToken = default)
    {
        if (!_accounts.TryGetValue(account.Id, out var stored))
        {
            return Task.FromResult(Result.Failure(AccountErrors.NotFound(account.Id)));
        }

        // Like the databases: an update never writes the owner role.
        Writes++;
        _accounts[account.Id] = stored.IsOwner == account.IsOwner ? account : account.WithOwner(stored.IsOwner, account.UpdatedAt);
        return Task.FromResult(Result.Success());
    }

    /// <inheritdoc/>
    public Task<bool> TransferOwnershipAsync(Guid fromAccountId, Guid toAccountId, DateTimeOffset changedAt, CancellationToken cancellationToken = default)
    {
        if (!_accounts.TryGetValue(fromAccountId, out var from) || !from.IsOwner
            || !_accounts.TryGetValue(toAccountId, out var to) || !to.IsServerAdmin)
        {
            return Task.FromResult(false);
        }

        _accounts[fromAccountId] = from.WithOwner(false, changedAt);
        _accounts[toAccountId] = to.WithOwner(true, changedAt);
        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Task<bool> SetOwnerIfNoneAsync(Guid accountId, DateTimeOffset changedAt, CancellationToken cancellationToken = default)
    {
        if (_accounts.Values.Any(account => account.IsOwner) || !_accounts.TryGetValue(accountId, out var target) || !target.IsServerAdmin)
        {
            return Task.FromResult(false);
        }

        _accounts[accountId] = target.WithOwner(true, changedAt);
        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Task<bool> SetFirstPinAsync(Guid accountId, Guid profileId, string pinHash, string pinKey, DateTimeOffset changedAt, CancellationToken cancellationToken = default)
    {
        if (!_accounts.TryGetValue(accountId, out var account) || account.Profiles.FirstOrDefault(each => each.Id == profileId) is not { PinHash: null } profile)
        {
            return Task.FromResult(false);
        }

        _accounts[accountId] = account.WithProfiles(account.Profiles.Select(each => each.Id == profileId ? profile.WithPin(pinHash, pinKey, changedAt) : each), changedAt).Value;
        return Task.FromResult(true);
    }

    /// <inheritdoc/>
    public Task<bool> DeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        Task.FromResult(!(_accounts.TryGetValue(id, out var account) && account.IsOwner) && _accounts.Remove(id));
}
