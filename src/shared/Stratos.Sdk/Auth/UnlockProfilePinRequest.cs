// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// Ends a profile's PIN lock at once with the account's password (DECISIONS.md D-16). Body of
/// <c>POST /api/v1/accounts/me/profiles/{id}/pin/unlock</c>.
/// </summary>
/// <param name="Password">The account's password.</param>
public sealed record UnlockProfilePinRequest(string Password)
{
    /// <summary>Returns a text form without the password.</summary>
    /// <returns>The record's name.</returns>
    public override string ToString() => $"{nameof(UnlockProfilePinRequest)} {{ {nameof(Password)} = *** }}";
}
