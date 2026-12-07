// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// An account: one household that signs in with one e-mail address and holds one or more profiles
/// (DECISIONS.md D-14).
/// </summary>
/// <param name="Id">The account's identifier.</param>
/// <param name="Email">The e-mail address the account signs in with.</param>
/// <param name="IsServerAdmin">Whether the account may manage the server.</param>
/// <param name="IsHousehold">Whether this is a household account, which starts from the server owner's own defaults (DECISIONS.md D-16).</param>
/// <param name="MaxConcurrentStreams">How many streams the account may play at the same time; 0 means no limit.</param>
/// <param name="HasAllLibraries">Whether the account sees every library, also those added later.</param>
/// <param name="Profiles">The profiles of the account. Never empty.</param>
/// <param name="CreatedAt">When the account was created.</param>
/// <param name="RatingCountry">The two-letter country code of the account's rating system; omitted when it follows the server's.</param>
/// <param name="LibraryIds">The libraries the account may see when it does not see all of them; omitted when it does.</param>
/// <param name="AllowsRemoteSignIn">
/// Whether the account may sign in from outside the home network when the server admin has limited remote sign-in to
/// selected accounts. Has no effect while that setting is off.
/// </param>
/// <param name="IsOwner">
/// Whether this is the server's owner (SSM-08.3): exactly one account, always a server admin, which cannot be deleted and
/// hands the role over only by an ownership transfer.
/// </param>
public sealed record AccountDto(
    Guid Id,
    string Email,
    bool IsServerAdmin,
    bool IsHousehold,
    int MaxConcurrentStreams,
    bool HasAllLibraries,
    IReadOnlyList<ProfileDto> Profiles,
    DateTimeOffset CreatedAt,
    string? RatingCountry = null,
    IReadOnlyList<Guid>? LibraryIds = null,
    bool AllowsRemoteSignIn = false,
    bool IsOwner = false);
