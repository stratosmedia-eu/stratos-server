// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// A new account (household) with its first profile, created by a server admin. Body of <c>POST /api/v1/accounts</c>.
/// </summary>
/// <param name="Email">The e-mail address the account signs in with.</param>
/// <param name="Password">The account's first password, exactly as typed.</param>
/// <param name="ProfileName">The display name of the account's first profile, which is its account admin.</param>
/// <param name="IsHousehold">Whether this is a household account (DECISIONS.md D-16).</param>
/// <param name="MaxConcurrentStreams">
/// How many streams the account may play at the same time; 0 means no limit. Omitted: no limit for a household
/// account, the server's default for any other.
/// </param>
/// <param name="RatingCountry">The two-letter country code of the account's rating system; omitted to follow the server's.</param>
/// <param name="Language">The language tag of the first profile; omitted to follow the server's language.</param>
public sealed record CreateAccountRequest(
    string Email,
    string Password,
    string ProfileName,
    bool IsHousehold = false,
    int? MaxConcurrentStreams = null,
    string? RatingCountry = null,
    string? Language = null)
{
    /// <summary>Returns a text form without the password.</summary>
    /// <returns>The record's members, with the password replaced by a placeholder.</returns>
    public override string ToString()
        => $"{nameof(CreateAccountRequest)} {{ {nameof(Email)} = {Email}, {nameof(Password)} = ***, {nameof(ProfileName)} = {ProfileName}, {nameof(IsHousehold)} = {IsHousehold} }}";
}
