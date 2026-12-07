// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Invites;

/// <summary>An invite as the server admin sees it in the list. The code is never part of it.</summary>
/// <param name="Id">The invite's identifier.</param>
/// <param name="Status">Where the invite stands.</param>
/// <param name="IsHousehold">Whether the new account becomes a household account.</param>
/// <param name="HasAllLibraries">Whether the new account sees every library.</param>
/// <param name="MaxConcurrentStreams">The new account's stream limit; 0 means none.</param>
/// <param name="AllowsRemoteSignIn">Whether the new account may sign in from outside when remote sign-in is limited.</param>
/// <param name="CreatedAt">When the invite was made.</param>
/// <param name="ExpiresAt">When it stops working.</param>
/// <param name="LibraryIds">The libraries of a guest invite; omitted for a household invite.</param>
/// <param name="Note">The admin's note; omitted when there is none.</param>
/// <param name="CreatedBy">The account that made the invite; omitted when that account was deleted.</param>
/// <param name="RedeemedAt">When it was redeemed; omitted until then.</param>
/// <param name="RedeemedAccountId">The account it created; omitted until then, or when that account was deleted.</param>
/// <param name="RevokedAt">When the admin withdrew it; omitted unless revoked.</param>
public sealed record InviteDto(
    Guid Id,
    InviteStatus Status,
    bool IsHousehold,
    bool HasAllLibraries,
    int MaxConcurrentStreams,
    bool AllowsRemoteSignIn,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    IReadOnlyList<Guid>? LibraryIds = null,
    string? Note = null,
    Guid? CreatedBy = null,
    DateTimeOffset? RedeemedAt = null,
    Guid? RedeemedAccountId = null,
    DateTimeOffset? RevokedAt = null);
