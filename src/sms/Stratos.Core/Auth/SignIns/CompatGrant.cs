// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Auth.SignIns;

/// <summary>Who a Jellyfin-compatible token belongs to (DECISIONS.md D-04, D-16).</summary>
/// <param name="AccountId">The account.</param>
/// <param name="ProfileId">The profile that appears as the Jellyfin user.</param>
/// <param name="ProfileName">The profile's name, the Jellyfin user name.</param>
/// <param name="Role">What the profile may manage.</param>
/// <param name="SignInId">The sign-in.</param>
/// <param name="Token">The opaque token, only right after the sign-in; <c>null</c> when a token was checked. Never logged.</param>
public sealed record CompatGrant(Guid AccountId, Guid ProfileId, string ProfileName, UserRole Role, Guid SignInId, string? Token = null)
{
    /// <summary>Returns a text form without the token.</summary>
    /// <returns>The record's members, with the token replaced by a placeholder.</returns>
    public override string ToString() =>
        $"{nameof(CompatGrant)} {{ {nameof(AccountId)} = {AccountId}, {nameof(ProfileId)} = {ProfileId}, {nameof(Role)} = {Role}, {nameof(SignInId)} = {SignInId}, {nameof(Token)} = {(Token is null ? "(none)" : "***")} }}";
}
