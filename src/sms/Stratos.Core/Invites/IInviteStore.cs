// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Results;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Invites;

/// <summary>Keeps the invites (PROF-01). Rows stay after use, expiry and revocation: they are the audit record.</summary>
public interface IInviteStore
{
    /// <summary>Stores a new invite with its libraries.</summary>
    /// <param name="invite">The invite.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when it is stored.</returns>
    Task AddAsync(Invite invite, CancellationToken cancellationToken = default);

    /// <summary>Finds an invite by the hash of its code, whatever its status.</summary>
    /// <param name="codeHash">The hash (<see cref="InviteCode.Hash"/>).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The invite, or <c>null</c>.</returns>
    Task<Invite?> FindByCodeHashAsync(byte[] codeHash, CancellationToken cancellationToken = default);

    /// <summary>Gets an invite by its identifier, whatever its status.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The invite, or <c>null</c>.</returns>
    Task<Invite?> GetByIdAsync(Guid id, CancellationToken cancellationToken = default);

    /// <summary>Lists invites, newest first.</summary>
    /// <param name="page">The page to return. It must be valid (<see cref="PageRequest.IsValid"/>).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The page and the total number of invites.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="page"/> is out of range.</exception>
    Task<(IReadOnlyList<Invite> Invites, int Total)> ListAsync(PageRequest page, CancellationToken cancellationToken = default);

    /// <summary>Withdraws an invite that was not used yet.</summary>
    /// <param name="id">The identifier.</param>
    /// <param name="revokedAt">When.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns><c>true</c> when a pending, unrevoked invite was revoked; <c>false</c> otherwise.</returns>
    Task<bool> RevokeAsync(Guid id, DateTimeOffset revokedAt, CancellationToken cancellationToken = default);

    /// <summary>
    /// Redeems an invite in one transaction: marks it used (only if it is still unused, unrevoked and unexpired at
    /// <paramref name="redeemedAt"/>), creates the account with its profiles, and gives it the invite's libraries.
    /// </summary>
    /// <param name="inviteId">The invite.</param>
    /// <param name="account">The new account.</param>
    /// <param name="redeemedAt">When.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, <see cref="InviteErrors.Invalid"/> when another request used the invite first or it ran out meanwhile, or
    /// <see cref="AccountErrors.EmailTaken"/>. Nothing is stored on failure.
    /// </returns>
    Task<Result> RedeemAsync(Guid inviteId, Account account, DateTimeOffset redeemedAt, CancellationToken cancellationToken = default);
}
