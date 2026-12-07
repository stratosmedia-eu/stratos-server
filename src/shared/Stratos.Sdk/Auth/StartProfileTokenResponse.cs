// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The answer of <c>PUT /api/v1/auth/start-profile</c> (GAPS #126): the start token the device keeps in its secure store in
/// place of the PIN and sends as <see cref="SwitchProfileRequest.StartToken"/> at an app start. It works only on this
/// device's sign-in and ends with it, with any change of the profile's PIN, and when the setting is turned off.
/// </summary>
/// <param name="StartToken">The token (opaque text).</param>
public sealed record StartProfileTokenResponse(string StartToken)
{
    /// <summary>Returns a text form without the token.</summary>
    /// <returns>The type name only.</returns>
    public override string ToString() => $"{nameof(StartProfileTokenResponse)} {{ {nameof(StartToken)} = *** }}";
}
