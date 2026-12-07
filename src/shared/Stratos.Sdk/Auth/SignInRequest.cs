// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The body of <c>POST /api/v1/auth/sign-in</c>: signs an account in on one device.
/// </summary>
/// <param name="Email">The e-mail address of the account.</param>
/// <param name="Password">The account password. Sent in the body only, never in a URL.</param>
/// <param name="Device">The device that is signing in.</param>
/// <remarks>
/// <see cref="ToString"/> leaves the password out, so the request can be logged safely.
/// </remarks>
public sealed record SignInRequest(string Email, string Password, DeviceInfoDto Device)
{
    /// <summary>Returns a text form without the password.</summary>
    /// <returns>The record's members, with the password replaced by a placeholder.</returns>
    public override string ToString()
        => $"{nameof(SignInRequest)} {{ {nameof(Email)} = {Email}, {nameof(Password)} = ***, {nameof(Device)} = {Device} }}";
}
