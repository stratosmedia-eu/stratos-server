// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Accounts.Commands;

/// <summary>
/// Hands the server's ownership to another server admin (SSM-08.3). Only the current owner can do it, and confirms with
/// the owner's own password; wrong passwords are slowed down like wrong sign-ins. Afterwards the old owner is a normal
/// server-admin account and the server has exactly one owner.
/// </summary>
/// <param name="accounts">The accounts.</param>
/// <param name="hasher">Checks the owner's password.</param>
/// <param name="throttle">Slows down wrong passwords per address.</param>
/// <param name="time">The clock.</param>
public sealed class TransferOwnershipHandler(IAccountRepository accounts, IPasswordHasher hasher, SignInThrottle throttle, TimeProvider time)
{
    /// <summary>Transfers the ownership.</summary>
    /// <param name="ownerId">The signed-in account that asks.</param>
    /// <param name="newOwnerId">The account that becomes the owner.</param>
    /// <param name="request">The owner's password.</param>
    /// <param name="callerAddress">Where the request comes from, for the throttle.</param>
    /// <param name="cancellationToken">Token to cancel the call.</param>
    /// <returns>
    /// Success, or <see cref="AccountErrors.NotOwner"/>, <see cref="AuthErrors.TooManyAttempts"/>,
    /// <see cref="AccountErrors.OwnerPasswordWrong"/>, <see cref="AccountErrors.NotFound(Guid)"/> or <see cref="AccountErrors.TransferTargetInvalid"/>.
    /// </returns>
    public async Task<Result> HandleAsync(Guid ownerId, Guid newOwnerId, TransferOwnershipRequest request, string? callerAddress, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var owner = await accounts.GetByIdAsync(ownerId, cancellationToken).ConfigureAwait(false);
        if (owner is not { IsOwner: true })
        {
            return AccountErrors.NotOwner;
        }

        // The throttle counts per key and address; a key with no "@" never meets an e-mail address.
        var key = "owner-transfer|" + ownerId.ToString("N");
        if (throttle.RetryAfter(key, callerAddress) > TimeSpan.Zero)
        {
            return AuthErrors.TooManyAttempts;
        }

        if (request.Password is not { Length: > 0 and <= PasswordPolicy.MaxLength }
            || hasher.Verify(request.Password, owner.PasswordHash) == PasswordCheck.Failed)
        {
            throttle.RecordFailure(key, callerAddress);
            return AccountErrors.OwnerPasswordWrong;
        }

        throttle.RecordSuccess(key, callerAddress);
        var target = await accounts.GetByIdAsync(newOwnerId, cancellationToken).ConfigureAwait(false);
        if (target is null)
        {
            return AccountErrors.NotFound(newOwnerId);
        }

        if (target.Id == owner.Id || !target.IsServerAdmin)
        {
            return AccountErrors.TransferTargetInvalid;
        }

        if (await accounts.TransferOwnershipAsync(owner.Id, target.Id, time.GetUtcNow(), cancellationToken).ConfigureAwait(false))
        {
            return Result.Success();
        }

        // Nothing moved: the target was deleted meanwhile, or the caller is no longer the owner.
        return await accounts.GetByIdAsync(target.Id, cancellationToken).ConfigureAwait(false) is null
            ? AccountErrors.NotFound(newOwnerId)
            : AccountErrors.NotOwner;
    }
}
