// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// Makes a profile the one this device starts in without asking (PROF-11, GAPS #126). Body of
/// <c>PUT /api/v1/auth/start-profile</c>; the PIN is checked once and the answer is a start token for this device's sign-in.
/// </summary>
/// <param name="ProfileId">The profile, which must belong to the signed-in account.</param>
/// <param name="Pin">The profile's PIN, when it has one.</param>
public sealed record StartProfileRequest(Guid ProfileId, string? Pin = null)
{
    /// <summary>Returns a text form without the PIN.</summary>
    /// <returns>The profile and whether a PIN was given.</returns>
    public override string ToString() =>
        $"{nameof(StartProfileRequest)} {{ {nameof(ProfileId)} = {ProfileId}, {nameof(Pin)} = {(Pin is null ? "(none)" : "***")} }}";
}
