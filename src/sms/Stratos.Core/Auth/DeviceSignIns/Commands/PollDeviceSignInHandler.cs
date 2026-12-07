// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Ids;
using Stratos.Core.Net;
using Stratos.Core.Results;

namespace Stratos.Core.Auth.DeviceSignIns.Commands;

/// <summary>
/// Answers a TV's poll (AUTH-07, RFC 8628 section 3.4): once its request is approved, starts its sign-in, as a
/// password sign-in would (DECISIONS.md D-16).
/// </summary>
/// <param name="requests">The waiting requests.</param>
/// <param name="accounts">Finds the account that approved.</param>
/// <param name="store">Stores the device and the sign-in.</param>
/// <param name="remote">Who may sign in from outside the home network (NET1-04), checked again for the device that polls.</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="time">The clock.</param>
public sealed class PollDeviceSignInHandler(DeviceSignInRequests requests, IAccountRepository accounts, ISignInStore store, RemoteSignInOptions remote, IIdGenerator ids, TimeProvider time)
{
    /// <summary>Polls with a device code.</summary>
    /// <param name="deviceCode">The device code as the TV sent it.</param>
    /// <param name="caller">Where the poll comes from: the tokens go to this caller, so the remote sign-in rule is checked for it.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The grant once approved (one use), or <see cref="DeviceSignInErrors.AuthorizationPending"/>,
    /// <see cref="DeviceSignInErrors.SlowDown"/>, <see cref="DeviceSignInErrors.AccessDenied"/>, or
    /// <see cref="DeviceSignInErrors.ExpiredToken"/>, or <see cref="DeviceSignInErrors.RemoteSignInNotAllowed"/>.
    /// </returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<SignInGrant>> HandleAsync(string? deviceCode, CallerOrigin caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var poll = requests.Poll(deviceCode);
        switch (poll.State)
        {
            case DeviceSignInState.Pending:
                return DeviceSignInErrors.AuthorizationPending;
            case DeviceSignInState.SlowDown:
                return DeviceSignInErrors.SlowDown;
            case DeviceSignInState.Denied:
                return DeviceSignInErrors.AccessDenied;
            case DeviceSignInState.Approved when poll.Device is { } waiting:
                return await SignInAsync(waiting, poll.AccountId, caller, cancellationToken).ConfigureAwait(false);
            default:
                return DeviceSignInErrors.ExpiredToken;
        }
    }

    private async Task<Result<SignInGrant>> SignInAsync(WaitingDevice waiting, Guid accountId, CallerOrigin caller, CancellationToken cancellationToken)
    {
        // The account may have been removed between the approval and this poll.
        if (await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false) is not { } account)
        {
            return DeviceSignInErrors.AccessDenied;
        }

        // The approval checked where the device started; the tokens go to whoever polls, so the rule holds for that caller too.
        if (!remote.Allows(account, caller))
        {
            return DeviceSignInErrors.RemoteSignInNotAllowed;
        }

        var now = time.GetUtcNow();
        var device = Device.Create(account.Id, waiting.DeviceId, waiting.Name, waiting.Client, waiting.ClientVersion, now);
        if (device.IsFailure)
        {
            return device.Error;
        }

        await store.UpsertDeviceAsync(device.Value, cancellationToken).ConfigureAwait(false);
        var profile = account.Profiles is [{ PinHash: null } only] && !account.RequiresPins ? only : null;
        var signIn = new SignIn(ids.NewId(), account.Id, device.Value.DeviceId, profile?.Id, SignInKind.Native, now, now + SignInLifetimes.NativeMaximum, now);
        var (token, hash) = RefreshTokenSecret.New();
        var expiresAt = now + SignInLifetimes.RefreshToken;
        await store.AddAsync(signIn, new RefreshToken(ids.NewId(), signIn.Id, account.Id, hash, now, expiresAt), cancellationToken).ConfigureAwait(false);
        return new SignInGrant(account.Id, profile?.Id, ProfileRoles.For(account.IsServerAdmin, profile?.IsAccountAdmin ?? false), signIn.Id, token, expiresAt);
    }
}
