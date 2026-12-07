// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The body of <c>POST /api/v1/auth/device/token</c>: the device asks whether its sign-in was approved. The answer is
/// <see cref="TokenResponse"/> once approved, or Problem Details with one of the codes
/// <c>deviceSignIn.authorizationPending</c>, <c>deviceSignIn.slowDown</c>, <c>deviceSignIn.accessDenied</c> and
/// <c>deviceSignIn.expiredToken</c> (RFC 8628, section 3.5).
/// </summary>
/// <param name="DeviceCode">The device code of <see cref="DeviceSignInStartResponse"/>. Sent in the body only.</param>
/// <remarks><see cref="ToString"/> leaves the device code out, so the request can be logged safely.</remarks>
public sealed record DeviceSignInTokenRequest(string DeviceCode)
{
    /// <summary>Returns a text form without the device code.</summary>
    /// <returns>The record's name, with the device code replaced by a placeholder.</returns>
    public override string ToString() => $"{nameof(DeviceSignInTokenRequest)} {{ {nameof(DeviceCode)} = *** }}";
}
