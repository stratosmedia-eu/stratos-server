// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Stratos.Core.Accounts;
using Stratos.Core.Auth.SecondFactors;
using Stratos.Core.Auth.SignIns;
using Stratos.Core.Net;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Auth.DeviceSignIns.Commands;

/// <summary>
/// Lets a signed-in app look at a waiting device and approve or refuse it (AUTH-07, DECISIONS.md D-42). The device is
/// signed in to the caller's account.
/// </summary>
/// <param name="requests">The waiting requests.</param>
/// <param name="accounts">Finds the approving account.</param>
/// <param name="secondFactors">Checks the account's second factor (D-34).</param>
/// <param name="throttle">Slows down wrong user codes and wrong authenticator codes, per account and per address.</param>
/// <param name="remote">Who may sign in from outside the home network (NET1-04).</param>
/// <param name="secondFactorAttempts">Counts wrong authenticator codes per account and locks entry after too many.</param>
/// <remarks>
/// An existing sign-in alone is not enough when the account has a second factor: approving needs a fresh code of the
/// authenticator app (2FA-R1 section 4). Refusing needs none. A wrong user code counts like a wrong password.
/// </remarks>
public sealed class ApproveDeviceSignInHandler(
    DeviceSignInRequests requests,
    IAccountRepository accounts,
    ISecondFactorVerifier secondFactors,
    SignInThrottle throttle,
    RemoteSignInOptions remote,
    SecondFactorAttempts secondFactorAttempts)
{
    /// <summary>Finds the device behind a user code, for the approving app to show.</summary>
    /// <param name="accountId">The signed-in account.</param>
    /// <param name="userCode">The code as typed or scanned.</param>
    /// <param name="caller">Where the approving app is, for the throttle.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The device, or <see cref="DeviceSignInErrors.UserCodeNotFound"/>, or <see cref="AuthErrors.TooManyAttempts"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="caller"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<DeviceSignInPendingDto>> CheckAsync(Guid accountId, string? userCode, CallerOrigin caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(caller);
        var found = FindWaiting(accountId, userCode, caller);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var device = found.Value.Device;
        var secondFactor = await secondFactors.HasFactorAsync(accountId, cancellationToken).ConfigureAwait(false);
        return new DeviceSignInPendingDto(device.Name, device.Client, device.ClientVersion, device.ExpiresAt, secondFactor, device.OutsideHomeNetwork ? true : null);
    }

    /// <summary>Approves or refuses the device behind a user code.</summary>
    /// <param name="accountId">The signed-in account; an approved device signs in to it.</param>
    /// <param name="request">The code, the answer, and the authenticator code where the account has one.</param>
    /// <param name="caller">Where the approving app is, for the throttle.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// Success, or <see cref="DeviceSignInErrors.UserCodeNotFound"/>, <see cref="AuthErrors.TooManyAttempts"/>,
    /// <see cref="DeviceSignInErrors.SecondFactorRequired"/>, <see cref="DeviceSignInErrors.SecondFactorInvalid"/>,
    /// <see cref="DeviceSignInErrors.SecondFactorLocked"/>,
    /// <see cref="DeviceSignInErrors.RemoteSignInNotAllowed"/>, or <see cref="AuthErrors.InvalidToken"/> (the account is gone).
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> or <paramref name="caller"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result> HandleAsync(Guid accountId, DeviceSignInApprovalRequest request, CallerOrigin caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(caller);

        var found = FindWaiting(accountId, request.UserCode, caller);
        if (found.IsFailure)
        {
            return found.Error;
        }

        var (code, device) = found.Value;
        if (!request.Allow)
        {
            return requests.Deny(code) ? Result.Success() : DeviceSignInErrors.UserCodeNotFound;
        }

        if (await accounts.GetByIdAsync(accountId, cancellationToken).ConfigureAwait(false) is not { } account)
        {
            return AuthErrors.InvalidToken;
        }

        if (await secondFactors.HasFactorAsync(accountId, cancellationToken).ConfigureAwait(false))
        {
            if (secondFactorAttempts.IsLocked(accountId))
            {
                return DeviceSignInErrors.SecondFactorLocked;
            }

            if (string.IsNullOrEmpty(request.SecondFactorCode))
            {
                return DeviceSignInErrors.SecondFactorRequired;
            }

            if (!await secondFactors.VerifyAsync(accountId, request.SecondFactorCode, cancellationToken).ConfigureAwait(false))
            {
                // One counter per account for every place a code is typed, with a hard lock (not only the delay below).
                secondFactorAttempts.RecordFailure(accountId);
                throttle.RecordFailure(ThrottleKey(accountId), caller.Address);
                return secondFactorAttempts.IsLocked(accountId) ? DeviceSignInErrors.SecondFactorLocked : DeviceSignInErrors.SecondFactorInvalid;
            }

            secondFactorAttempts.Reset(accountId);
        }

        // The rule is about where the device is, not where the phone is: a phone outside may let in a TV at home.
        if (!remote.Allows(account, device.Caller))
        {
            return DeviceSignInErrors.RemoteSignInNotAllowed;
        }

        if (!requests.Approve(code, accountId))
        {
            return DeviceSignInErrors.UserCodeNotFound;
        }

        throttle.RecordSuccess(ThrottleKey(accountId), caller.Address);
        return Result.Success();
    }

    // The throttle counts per account and per address pair; a key with no "@" never meets an e-mail address.
    private static string ThrottleKey(Guid accountId) => "device-sign-in|" + accountId.ToString("N", CultureInfo.InvariantCulture);

    private Result<(string Code, WaitingDevice Device)> FindWaiting(Guid accountId, string? userCode, CallerOrigin caller)
    {
        var key = ThrottleKey(accountId);
        if (throttle.RetryAfter(key, caller.Address, !caller.IsLocalNetwork) > TimeSpan.Zero)
        {
            return AuthErrors.TooManyAttempts;
        }

        if (DeviceUserCode.Normalize(userCode) is not { } code || requests.Find(code) is not { } device)
        {
            throttle.RecordFailure(key, caller.Address);
            return DeviceSignInErrors.UserCodeNotFound;
        }

        return (code, device);
    }
}
