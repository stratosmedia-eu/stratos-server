// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>Sets, changes, or removes a profile's PIN, for an account admin. Body of <c>PUT /api/v1/accounts/me/profiles/{id}/pin</c>.</summary>
/// <param name="Pin">The new PIN (4 to 8 digits); omitted to remove the PIN.</param>
public sealed record SetProfilePinRequest(string? Pin = null)
{
    /// <summary>Returns a text form without the PIN.</summary>
    /// <returns>Whether a PIN was given.</returns>
    public override string ToString() => $"{nameof(SetProfilePinRequest)} {{ {nameof(Pin)} = {(Pin is null ? "(none)" : "***")} }}";
}
