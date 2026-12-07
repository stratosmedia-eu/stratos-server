// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk.Invites;

namespace Stratos.Core.Invites;

/// <summary>
/// An invite to the server (PROF-01, DECISIONS.md D-14, D-16): made by the server admin, redeemed once by the invited
/// person, who gets an account (household) of their own with the access and limits written here.
/// </summary>
/// <param name="Id">The identifier.</param>
/// <param name="CodeHash">The SHA-256 hash of the normalized code (<see cref="InviteCode"/>).</param>
/// <param name="IsHousehold">Whether the new account is a household account.</param>
/// <param name="HasAllLibraries">Whether the new account sees every library (always for a household invite).</param>
/// <param name="LibraryIds">The libraries of a guest invite; empty otherwise.</param>
/// <param name="MaxConcurrentStreams">The new account's stream limit; 0 means none.</param>
/// <param name="AllowsRemoteSignIn">Whether the new account may sign in from outside when remote sign-in is limited.</param>
/// <param name="Note">The admin's note, or <c>null</c>.</param>
/// <param name="CreatedBy">The account that made it, or <c>null</c> once that account is gone.</param>
/// <param name="CreatedAt">When it was made.</param>
/// <param name="ExpiresAt">When it stops working.</param>
/// <param name="RedeemedAt">When it was redeemed, or <c>null</c>.</param>
/// <param name="RedeemedAccountId">The account it created, or <c>null</c>.</param>
/// <param name="RevokedAt">When it was withdrawn, or <c>null</c>.</param>
public sealed record Invite(
    Guid Id,
    byte[] CodeHash,
    bool IsHousehold,
    bool HasAllLibraries,
    IReadOnlyList<Guid> LibraryIds,
    int MaxConcurrentStreams,
    bool AllowsRemoteSignIn,
    string? Note,
    Guid? CreatedBy,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RedeemedAt = null,
    Guid? RedeemedAccountId = null,
    DateTimeOffset? RevokedAt = null)
{
    /// <summary>The default lifetime of an invite (security.md: invite bundles, 7 days).</summary>
    public static readonly TimeSpan DefaultLifetime = TimeSpan.FromDays(7);

    /// <summary>The shortest lifetime an admin can choose.</summary>
    public static readonly TimeSpan MinLifetime = TimeSpan.FromHours(1);

    /// <summary>The longest lifetime an admin can choose.</summary>
    public static readonly TimeSpan MaxLifetime = TimeSpan.FromDays(30);

    /// <summary>Tells where the invite stands at a moment.</summary>
    /// <param name="now">The moment.</param>
    /// <returns>Redeemed and revoked win over expired.</returns>
    public InviteStatus StatusAt(DateTimeOffset now) =>
        RedeemedAt is not null ? InviteStatus.Redeemed
        : RevokedAt is not null ? InviteStatus.Revoked
        : now >= ExpiresAt ? InviteStatus.Expired
        : InviteStatus.Pending;

    /// <summary>Converts the invite to the API contract.</summary>
    /// <param name="now">The moment the status is for.</param>
    /// <returns>The invite as the admin sees it, without the code.</returns>
    public InviteDto ToDto(DateTimeOffset now) => new(
        Id,
        StatusAt(now),
        IsHousehold,
        HasAllLibraries,
        MaxConcurrentStreams,
        AllowsRemoteSignIn,
        CreatedAt,
        ExpiresAt,
        HasAllLibraries ? null : [.. LibraryIds.Order()],
        Note,
        CreatedBy,
        RedeemedAt,
        RedeemedAccountId,
        RevokedAt);
}
