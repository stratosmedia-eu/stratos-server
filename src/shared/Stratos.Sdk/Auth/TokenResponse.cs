// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The tokens returned by sign-in, refresh, and profile switch.
/// </summary>
/// <param name="AccessToken">
/// The JWT for the <c>Authorization: Bearer</c> header. Signed by the server (EdDSA), valid for 15 minutes.
/// </param>
/// <param name="ExpiresAt">When <paramref name="AccessToken"/> expires.</param>
/// <param name="AccountId">The account that is signed in.</param>
/// <param name="Role">What the profile may manage; <c>viewer</c> before a profile is chosen.</param>
/// <param name="ProfileId">
/// The profile the access token is for. Omitted before the device chose one (DECISIONS.md D-16: a device signs in as
/// the account, and the profile is picked on the device afterwards).
/// </param>
/// <param name="RefreshToken">
/// The token for the next refresh. Omitted for web clients, which get it in an HttpOnly cookie, and
/// when a profile switch keeps the current one.
/// </param>
/// <param name="RefreshTokenExpiresAt">When <paramref name="RefreshToken"/> expires. Omitted together with it.</param>
/// <remarks>
/// <see cref="ToString"/> leaves both tokens out, so the response can be logged safely.
/// </remarks>
public sealed record TokenResponse(
    string AccessToken,
    DateTimeOffset ExpiresAt,
    Guid AccountId,
    UserRole Role,
    Guid? ProfileId = null,
    string? RefreshToken = null,
    DateTimeOffset? RefreshTokenExpiresAt = null)
{
    /// <summary>Returns a text form without the tokens.</summary>
    /// <returns>The record's members, with the tokens replaced by a placeholder.</returns>
    public override string ToString()
        => $"{nameof(TokenResponse)} {{ {nameof(AccountId)} = {AccountId}, {nameof(ProfileId)} = {ProfileId}, "
            + $"{nameof(Role)} = {Role}, {nameof(ExpiresAt)} = {ExpiresAt:O}, {nameof(AccessToken)} = ***, "
            + $"{nameof(RefreshToken)} = {(RefreshToken is null ? "(none)" : "***")} }}";
}
