// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SignIns;

/// <summary>One refresh token as the server stores it: only its hash, never the token (security.md).</summary>
/// <param name="Id">The identifier.</param>
/// <param name="SignInId">The sign-in (token family) it belongs to.</param>
/// <param name="AccountId">The account.</param>
/// <param name="TokenHash">The SHA-256 hash of the token (<see cref="RefreshTokenSecret"/>).</param>
/// <param name="CreatedAt">When it was issued, in UTC.</param>
/// <param name="ExpiresAt">When it stops working, in UTC.</param>
/// <param name="RotatedAt">When it was exchanged for a successor, or <c>null</c>.</param>
/// <param name="RevokedAt">When it was ended, or <c>null</c>.</param>
/// <param name="ReplacedById">The successor it was exchanged for, or <c>null</c>.</param>
public sealed record RefreshToken(
    Guid Id,
    Guid SignInId,
    Guid AccountId,
    byte[] TokenHash,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset? RotatedAt = null,
    DateTimeOffset? RevokedAt = null,
    Guid? ReplacedById = null);
