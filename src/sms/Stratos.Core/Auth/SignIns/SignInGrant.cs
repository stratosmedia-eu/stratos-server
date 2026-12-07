// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Auth.SignIns;

/// <summary>What a successful sign-in or refresh gives: who is signed in, and the refresh token for the next refresh.</summary>
/// <param name="AccountId">The account.</param>
/// <param name="ProfileId">The chosen profile, or <c>null</c> before the device picked one.</param>
/// <param name="Role">What the chosen profile may manage (<see cref="UserRole.Viewer"/> before a profile is chosen).</param>
/// <param name="SignInId">The sign-in, the <c>sid</c> of the access token.</param>
/// <param name="RefreshToken">The new refresh token, as the client gets it. Never logged.</param>
/// <param name="RefreshTokenExpiresAt">When the refresh token stops working.</param>
public sealed record SignInGrant(
    Guid AccountId,
    Guid? ProfileId,
    UserRole Role,
    Guid SignInId,
    string RefreshToken,
    DateTimeOffset RefreshTokenExpiresAt)
{
    /// <summary>Returns a text form without the refresh token.</summary>
    /// <returns>The record's members, with the token replaced by a placeholder.</returns>
    public override string ToString() =>
        $"{nameof(SignInGrant)} {{ {nameof(AccountId)} = {AccountId}, {nameof(ProfileId)} = {ProfileId}, {nameof(Role)} = {Role}, {nameof(SignInId)} = {SignInId}, {nameof(RefreshToken)} = *** }}";
}
