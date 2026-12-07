// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// A change of the caller's own password. Body of <c>POST /api/v1/auth/password</c>.
/// </summary>
/// <param name="CurrentPassword">The password the account has now.</param>
/// <param name="NewPassword">The new password, exactly as typed.</param>
public sealed record ChangePasswordRequest(string CurrentPassword, string NewPassword)
{
    /// <summary>Returns a text form without the passwords.</summary>
    /// <returns>The name of the record with placeholders.</returns>
    public override string ToString()
        => $"{nameof(ChangePasswordRequest)} {{ {nameof(CurrentPassword)} = ***, {nameof(NewPassword)} = *** }}";
}
