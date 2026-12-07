// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Auth.SecondFactors;
using Stratos.Core.Ids;
using Stratos.Core.Net;
using Stratos.Core.Results;
using Stratos.Sdk.Auth;

namespace Stratos.Core.Auth.SignIns.Commands;

/// <summary>Signs an account in on a device with e-mail and password, and starts a sign-in (DECISIONS.md D-16).</summary>
/// <param name="accounts">Finds the account.</param>
/// <param name="store">Stores the device and the sign-in.</param>
/// <param name="hasher">Checks the password.</param>
/// <param name="throttle">Slows down repeated failures (no lockout).</param>
/// <param name="remote">Who may sign in from outside the home network (NET1-04).</param>
/// <param name="secondFactorAttempts">Unlocked by a successful password sign-in (AUTH-07 review).</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// The answer never says which part was wrong, and an unknown e-mail address costs the same password work as a known
/// one. A device signs in as the account; the profile is chosen on the device afterwards, except that an account with
/// exactly one profile and no PIN starts on that profile.
/// </remarks>
public sealed class SignInHandler(IAccountRepository accounts, ISignInStore store, IPasswordHasher hasher, SignInThrottle throttle, RemoteSignInOptions remote, SecondFactorAttempts secondFactorAttempts, IIdGenerator ids, TimeProvider time)
{
    /// <summary>Checks the credentials and starts a sign-in.</summary>
    /// <param name="request">E-mail address, password, and the device.</param>
    /// <param name="caller">Where the caller is, for the throttle and the remote sign-in rule (NET1-04).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The grant, or <see cref="AuthErrors.InvalidCredentials"/>, <see cref="AuthErrors.TooManyAttempts"/> (before the
    /// password is even looked at), <see cref="AuthErrors.RemoteSignInNotAllowed"/> (a remote caller, an account without
    /// remote sign-in: the endpoint answers it like wrong credentials), or <see cref="SignInErrors.DeviceInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="request"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<SignInGrant>> HandleAsync(SignInRequest request, CallerOrigin caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(caller);

        var email = request.Email ?? string.Empty;
        var clientAddress = caller.Address;
        if (throttle.RetryAfter(email, clientAddress, !caller.IsLocalNetwork) > TimeSpan.Zero)
        {
            return AuthErrors.TooManyAttempts;
        }

        // The device first: a broken one is refused before the password is looked at, so that the answer says nothing
        // about the password and clears no failure count (SEC-R4, M2).
        var deviceId = request.Device?.DeviceId ?? Guid.Empty;
        if (Device.Check(deviceId, request.Device?.Name, request.Device?.Client, request.Device?.ClientVersion) is { IsFailure: true } invalidDevice)
        {
            return invalidDevice.Error;
        }

        var account = request.Email is { Length: > 0 and <= Account.MaxEmailLength }
            ? await accounts.GetByEmailAsync(request.Email, cancellationToken).ConfigureAwait(false)
            : null;
        var check = request.Password is { Length: > 0 and <= PasswordPolicy.MaxLength }
            ? hasher.Verify(request.Password, account?.PasswordHash)
            : PasswordCheck.Failed;
        if (account is null || check == PasswordCheck.Failed)
        {
            throttle.RecordFailure(email, clientAddress);
            return AuthErrors.InvalidCredentials;
        }

        if (!remote.Allows(account, caller))
        {
            // Counted like a wrong password, and answered like one, so guessing from outside learns nothing.
            throttle.RecordFailure(email, clientAddress);
            return AuthErrors.RemoteSignInNotAllowed;
        }

        var now = time.GetUtcNow();
        var device = Device.Create(account.Id, deviceId, request.Device?.Name, request.Device?.Client, request.Device?.ClientVersion, now);
        if (device.IsFailure)
        {
            return device.Error;
        }

        // Only once everything passed.
        throttle.RecordSuccess(email, clientAddress);
        secondFactorAttempts.Reset(account.Id);

        if (check == PasswordCheck.SuccessRehashNeeded)
        {
            // Best effort: a failed upgrade leaves the old hash, which still verifies.
            await accounts.UpdateAsync(account.WithPasswordHash(hasher.Hash(request.Password), now), cancellationToken).ConfigureAwait(false);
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
