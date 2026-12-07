// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Ids;
using Stratos.Core.Net;
using Stratos.Core.Results;

namespace Stratos.Core.Auth.SignIns.Commands;

/// <summary>
/// Signs a Jellyfin app in (AUTH-04.8, JFC-02): the account's e-mail address and password, with the same throttle and the
/// same answers as the native sign-in, and one opaque token that lives while it is used (DECISIONS.md D-04, D-16).
/// </summary>
/// <param name="accounts">Finds the account.</param>
/// <param name="store">Stores the device and the sign-in.</param>
/// <param name="hasher">Checks the password.</param>
/// <param name="throttle">Slows down repeated failures; shared with the native sign-in.</param>
/// <param name="remote">Who may sign in from outside the home network (NET1-04).</param>
/// <param name="ids">Creates the identifiers.</param>
/// <param name="time">The clock.</param>
/// <remarks>
/// <para>
/// A profile appears as a Jellyfin user (D-04). Jellyfin apps have no profile step after the sign-in, so the user name
/// chooses it: <c>e-mail</c> signs in to the account's default profile (its first account admin), and
/// <c>e-mail/Profile name</c> to the named profile. The account's password stands for the profile's PIN: whoever types
/// it may open any profile of the account.
/// </para>
/// </remarks>
public sealed class CompatSignInHandler(IAccountRepository accounts, ISignInStore store, IPasswordHasher hasher, SignInThrottle throttle, RemoteSignInOptions remote, IIdGenerator ids, TimeProvider time)
{
    /// <summary>The character between the e-mail address and the profile name in a user name.</summary>
    public const char ProfileSeparator = '/';

    /// <summary>Checks the credentials and starts a compatible sign-in.</summary>
    /// <param name="userName">The user name the app sent: the e-mail address, optionally followed by <c>/</c> and a profile name.</param>
    /// <param name="password">The password the app sent.</param>
    /// <param name="device">The app's description of itself.</param>
    /// <param name="caller">Where the caller is, for the throttle and the remote sign-in rule (NET1-04).</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>
    /// The grant with its token, or <see cref="AuthErrors.InvalidCredentials"/> (also for an unknown profile name, so that
    /// names cannot be probed), <see cref="AuthErrors.TooManyAttempts"/>, <see cref="AuthErrors.RemoteSignInNotAllowed"/>, or
    /// <see cref="SignInErrors.DeviceInvalid"/>.
    /// </returns>
    /// <exception cref="ArgumentNullException">Thrown when <paramref name="device"/> is <c>null</c>.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public async Task<Result<CompatGrant>> HandleAsync(string? userName, string? password, CompatDevice device, CallerOrigin caller, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(device);
        ArgumentNullException.ThrowIfNull(caller);

        var (email, profileName) = Split(userName);
        var clientAddress = caller.Address;
        if (throttle.RetryAfter(email, clientAddress, !caller.IsLocalNetwork) > TimeSpan.Zero)
        {
            return AuthErrors.TooManyAttempts;
        }

        // The device first: a broken one is refused before the password and the profile name are looked at, so that the
        // answer says nothing about them and clears no failure count (SEC-R4, M2).
        if (Device.Check(device.ToDeviceGuid(), device.Name, device.Client, device.ClientVersion) is { IsFailure: true } invalidDevice)
        {
            return invalidDevice.Error;
        }

        var account = email is { Length: > 0 and <= Account.MaxEmailLength }
            ? await accounts.GetByEmailAsync(email, cancellationToken).ConfigureAwait(false)
            : null;
        var check = password is { Length: > 0 and <= PasswordPolicy.MaxLength }
            ? hasher.Verify(password, account?.PasswordHash)
            : PasswordCheck.Failed;
        var profile = account is null ? null
            : profileName is null ? account.Profiles.FirstOrDefault(each => each.IsAccountAdmin)
            : account.Profiles.FirstOrDefault(each => string.Equals(each.Name, profileName, StringComparison.OrdinalIgnoreCase));
        if (account is null || check == PasswordCheck.Failed || profile is null)
        {
            throttle.RecordFailure(email, clientAddress);
            return AuthErrors.InvalidCredentials;
        }

        if (!remote.Allows(account, caller))
        {
            throttle.RecordFailure(email, clientAddress);
            return AuthErrors.RemoteSignInNotAllowed;
        }

        var now = time.GetUtcNow();
        var stored = Device.Create(account.Id, device.ToDeviceGuid(), device.Name, device.Client, device.ClientVersion, now);
        if (stored.IsFailure)
        {
            return stored.Error;
        }

        // Only once everything passed.
        throttle.RecordSuccess(email, clientAddress);

        if (check == PasswordCheck.SuccessRehashNeeded)
        {
            await accounts.UpdateAsync(account.WithPasswordHash(hasher.Hash(password!), now), cancellationToken).ConfigureAwait(false);
        }

        await store.UpsertDeviceAsync(stored.Value, cancellationToken).ConfigureAwait(false);
        var expiresAt = now + SignInLifetimes.CompatSliding;
        var signIn = new SignIn(ids.NewId(), account.Id, stored.Value.DeviceId, profile.Id, SignInKind.Compat, now, expiresAt, now);
        var (token, hash) = RefreshTokenSecret.New();
        await store.AddAsync(signIn, new RefreshToken(ids.NewId(), signIn.Id, account.Id, hash, now, expiresAt), cancellationToken).ConfigureAwait(false);
        return new CompatGrant(account.Id, profile.Id, profile.Name, ProfileRoles.For(account.IsServerAdmin, profile.IsAccountAdmin), signIn.Id, token);
    }

    private static (string Email, string? ProfileName) Split(string? userName)
    {
        var text = userName?.Trim() ?? string.Empty;
        var separator = text.IndexOf(ProfileSeparator, StringComparison.Ordinal);
        return separator < 0
            ? (text, null)
            : (text[..separator].Trim(), text[(separator + 1)..].Trim() is { Length: > 0 } name ? name : null);
    }
}
