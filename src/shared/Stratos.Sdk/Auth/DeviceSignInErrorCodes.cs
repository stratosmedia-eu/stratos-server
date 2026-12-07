// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The Problem Details codes of a device sign-in (AUTH-07) that a client acts on. The four poll answers carry the names
/// of RFC 8628, section 3.5.
/// </summary>
public static class DeviceSignInErrorCodes
{
    /// <summary>Nobody has answered yet: poll again after the interval.</summary>
    public const string AuthorizationPending = "deviceSignIn.authorizationPending";

    /// <summary>Polled too soon: wait five seconds longer from now on.</summary>
    public const string SlowDown = "deviceSignIn.slowDown";

    /// <summary>The sign-in was refused: stop.</summary>
    public const string AccessDenied = "deviceSignIn.accessDenied";

    /// <summary>The device code expired or was used: start again.</summary>
    public const string ExpiredToken = "deviceSignIn.expiredToken";

    /// <summary>No device waits with this user code.</summary>
    public const string UserCodeNotFound = "deviceSignIn.userCodeNotFound";

    /// <summary>Approving needs the code of the account's authenticator app.</summary>
    public const string SecondFactorRequired = "deviceSignIn.secondFactorRequired";

    /// <summary>The authenticator code was wrong or used already.</summary>
    public const string SecondFactorInvalid = "deviceSignIn.secondFactorInvalid";

    /// <summary>Too many wrong authenticator codes: approving needs a password sign-in of the account first.</summary>
    public const string SecondFactorLocked = "deviceSignIn.secondFactorLocked";
}
