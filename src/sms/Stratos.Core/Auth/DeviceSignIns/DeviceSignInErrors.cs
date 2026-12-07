// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Results;

namespace Stratos.Core.Auth.DeviceSignIns;

/// <summary>
/// The errors of a device sign-in approved on a phone (AUTH-07). Codes start with <c>deviceSignIn.</c>; the four poll
/// answers carry the names of RFC 8628, section 3.5. The codes clients act on are also in
/// <see cref="Stratos.Sdk.Auth.DeviceSignInErrorCodes"/> (a test keeps both the same); the literals stay here for the
/// string catalogue's check.
/// </summary>
public static class DeviceSignInErrors
{
    /// <summary>Gets the poll answer while nobody has approved or refused the device yet: poll again after the interval.</summary>
    public static Error AuthorizationPending { get; } = Error.Validation(
        "deviceSignIn.authorizationPending",
        "The sign-in waits for approval on a phone or computer.");

    /// <summary>Gets the poll answer to a device that polls faster than its interval; the interval grows by five seconds.</summary>
    public static Error SlowDown { get; } = Error.RateLimited(
        "deviceSignIn.slowDown",
        "Polling too fast. Wait longer between two polls.");

    /// <summary>Gets the poll answer once the request was refused, or the account it was approved for is gone. The device stops polling.</summary>
    public static Error AccessDenied { get; } = Error.Forbidden(
        "deviceSignIn.accessDenied",
        "The sign-in was refused.");

    /// <summary>Gets the poll answer to a device code that expired, was used, or never existed. The device starts again.</summary>
    public static Error ExpiredToken { get; } = Error.Validation(
        "deviceSignIn.expiredToken",
        "The code has expired. Start the sign-in again.");

    /// <summary>Gets the error for a user code that no waiting device shows (wrong, expired, or already answered).</summary>
    public static Error UserCodeNotFound { get; } = Error.NotFound(
        "deviceSignIn.userCodeNotFound",
        "No device is waiting with this code. Check the code on the TV.");

    /// <summary>Gets the error for too many open requests from one address, or on the whole server.</summary>
    public static Error TooManyRequests { get; } = Error.RateLimited(
        "deviceSignIn.tooManyRequests",
        "Too many sign-ins are waiting. Wait a few minutes and try again.");

    /// <summary>Gets the error for an approval without the code of the account's authenticator app (DECISIONS.md D-34).</summary>
    public static Error SecondFactorRequired { get; } = Error.Forbidden(
        "deviceSignIn.secondFactorRequired",
        "Enter the code from your authenticator app to approve this device.");

    /// <summary>Gets the error for an approval with a wrong or already used authenticator code.</summary>
    public static Error SecondFactorInvalid { get; } = Error.Forbidden(
        "deviceSignIn.secondFactorInvalid",
        "The authenticator code is not correct.");

    /// <summary>
    /// Gets the error after too many wrong authenticator codes for the account: code entry stays locked until the account
    /// signs in with its password again.
    /// </summary>
    public static Error SecondFactorLocked { get; } = Error.Forbidden(
        "deviceSignIn.secondFactorLocked",
        "Too many wrong authenticator codes. Sign in again with your password, then approve the device.");

    /// <summary>
    /// Gets the error for an approval of a device outside the home network for an account that may sign in only at home
    /// (NET1-04).
    /// </summary>
    public static Error RemoteSignInNotAllowed { get; } = Error.Forbidden(
        "deviceSignIn.remoteSignInNotAllowed",
        "This account can sign in only on the home network, and the device is outside it.");
}
