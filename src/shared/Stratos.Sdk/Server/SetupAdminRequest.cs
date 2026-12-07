// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Server;

/// <summary>
/// The answers of the first-run wizard: the server's regional settings and its first admin account. Body of
/// <c>POST /api/v1/setup/admin</c>, which works only while the server has no account (DECISIONS.md D-16).
/// </summary>
/// <param name="Email">The e-mail address the admin signs in with.</param>
/// <param name="Password">The admin's password, exactly as typed.</param>
/// <param name="ProfileName">The display name of the admin's own profile.</param>
/// <param name="TimeZone">The server's time zone as an IANA name (<c>Europe/Zagreb</c>).</param>
/// <param name="TimeFormat">The 12- or 24-hour clock.</param>
/// <param name="DateFormat">The order of day, month, and year.</param>
/// <param name="ServerLanguage">The server's default language as a language tag (<c>hr</c>, <c>en-GB</c>).</param>
/// <param name="AdminLanguage">The language of the admin's profile.</param>
/// <param name="SetupCode">
/// The one-time setup code from the server's log or data directory. Needed by every caller that is not on the
/// server's own machine.
/// </param>
/// <param name="AdminPath">
/// The path of the web admin that the admin chose (letters, digits, dashes; at least 6 characters; no common name such as
/// <c>admin</c>). Omitted: the server makes a random one and returns it.
/// </param>
public sealed record SetupAdminRequest(
    string Email,
    string Password,
    string ProfileName,
    string TimeZone,
    TimeFormat TimeFormat,
    DateFormat DateFormat,
    string ServerLanguage,
    string AdminLanguage,
    string? SetupCode = null,
    string? AdminPath = null)
{
    /// <summary>Returns a text form without the password and the setup code.</summary>
    /// <returns>The record's members, with the secrets replaced by a placeholder.</returns>
    public override string ToString()
        => $"{nameof(SetupAdminRequest)} {{ {nameof(Email)} = {Email}, {nameof(Password)} = ***, {nameof(ProfileName)} = {ProfileName}, "
            + $"{nameof(TimeZone)} = {TimeZone}, {nameof(TimeFormat)} = {TimeFormat}, {nameof(DateFormat)} = {DateFormat}, "
            + $"{nameof(ServerLanguage)} = {ServerLanguage}, {nameof(AdminLanguage)} = {AdminLanguage}, {nameof(SetupCode)} = {(SetupCode is null ? "none" : "***")}, "
            + $"{nameof(AdminPath)} = {(AdminPath is null ? "none" : "set")} }}";
}
