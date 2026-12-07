// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Auth;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Accounts.Queries;

/// <summary>Reads accounts with their profiles for the admin screens. Read side only; never returns a password or PIN hash.</summary>
public interface IAccountQueries
{
    /// <summary>Lists the accounts of the server, ordered by e-mail address.</summary>
    /// <param name="page">The page to return. It must be valid (<see cref="PageRequest.IsValid"/>).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>One page of accounts, each with its profiles in the order they were created.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="page"/> is out of range.</exception>
    Task<PagedResult<AccountDto>> ListAsync(PageRequest page, CancellationToken cancellationToken = default);

    /// <summary>Gets one account with its profiles.</summary>
    /// <param name="id">The identifier of the account.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The account, or <c>null</c> when none has this identifier.</returns>
    Task<AccountDto?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);
}
