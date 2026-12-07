// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Invites;

/// <summary>
/// Redeems an invite: creates the invited person's own account, whose first profile is its account admin. Body of
/// <c>POST /api/v1/invites/redeem</c>. Afterwards the person signs in with the e-mail address and password as usual.
/// </summary>
/// <param name="Code">The invite code, with or without dashes, in any case.</param>
/// <param name="Email">The e-mail address the new account signs in with.</param>
/// <param name="Password">The new account's password, exactly as typed.</param>
/// <param name="ProfileName">The name of the first profile.</param>
/// <param name="Language">The language tag of the first profile; omitted to follow the server's language.</param>
public sealed record RedeemInviteRequest(string Code, string Email, string Password, string ProfileName, string? Language = null)
{
    /// <summary>Returns a text form without the code and the password.</summary>
    /// <returns>The record's members, with the secrets replaced by a placeholder.</returns>
    public override string ToString()
        => $"{nameof(RedeemInviteRequest)} {{ {nameof(Code)} = ***, {nameof(Email)} = {Email}, {nameof(Password)} = ***, {nameof(ProfileName)} = {ProfileName} }}";
}
