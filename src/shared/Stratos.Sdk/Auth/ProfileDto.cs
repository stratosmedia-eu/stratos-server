// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// One person inside an account (household), with their own history, resume points, and access rules.
/// </summary>
/// <param name="Id">The profile's identifier on this server.</param>
/// <param name="AccountId">The account the profile belongs to.</param>
/// <param name="HouseholdProfileId">
/// The identifier that links the same person's profiles across servers (DECISIONS.md D-14). Clients
/// use it to keep a household in step on every server the user can reach.
/// </param>
/// <param name="Name">The display name.</param>
/// <param name="Role">What the profile may manage.</param>
/// <param name="HasPin">Whether switching to the profile asks for a PIN. The PIN itself is never sent.</param>
/// <param name="IsKid">Whether this is a child's profile, which gets the simplified kids interface.</param>
/// <param name="AvatarUrl">The avatar image, as a URL reference resolved against the server's base URL.</param>
/// <param name="Language">The profile's language tag; omitted when it follows the server's language.</param>
public sealed record ProfileDto(
    Guid Id,
    Guid AccountId,
    Guid HouseholdProfileId,
    string Name,
    UserRole Role,
    bool HasPin,
    bool IsKid,
    string? AvatarUrl = null,
    string? Language = null);
