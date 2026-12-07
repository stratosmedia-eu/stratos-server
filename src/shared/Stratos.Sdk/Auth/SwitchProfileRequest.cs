// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// Chooses the profile on a signed-in device (DECISIONS.md D-16). Body of <c>POST /api/v1/auth/profile</c>; the answer
/// is a new access token for that profile. The refresh token stays the same.
/// </summary>
/// <param name="ProfileId">The profile, which must belong to the signed-in account.</param>
/// <param name="Pin">The profile's PIN, when it has one.</param>
/// <param name="StartToken">
/// In place of the PIN: this device's start token for the profile (GAPS #126, from <c>PUT /api/v1/auth/start-profile</c>).
/// It counts only on the sign-in it was issued to.
/// </param>
public sealed record SwitchProfileRequest(Guid ProfileId, string? Pin = null, string? StartToken = null)
{
    /// <summary>Returns a text form without the PIN and the start token.</summary>
    /// <returns>The profile and whether a PIN or a start token was given.</returns>
    public override string ToString() =>
        $"{nameof(SwitchProfileRequest)} {{ {nameof(ProfileId)} = {ProfileId}, {nameof(Pin)} = {(Pin is null ? "(none)" : "***")}, {nameof(StartToken)} = {(StartToken is null ? "(none)" : "***")} }}";
}
