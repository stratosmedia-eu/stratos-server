// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SignIns;

/// <summary>
/// One sign-in of an account on one device (GLOSSARY "sign-in", DECISIONS.md D-16): the family of its refresh tokens and
/// the <c>sid</c> of its access tokens. Ending it ends every token it gave out.
/// </summary>
/// <param name="Id">The identifier, also the <c>sid</c> claim.</param>
/// <param name="AccountId">The account that signed in.</param>
/// <param name="DeviceId">The install it signed in from.</param>
/// <param name="ProfileId">The profile chosen on the device, or <c>null</c> before one was chosen.</param>
/// <param name="Kind">Native tokens or the Jellyfin-compatible token.</param>
/// <param name="CreatedAt">When the sign-in began, in UTC.</param>
/// <param name="ExpiresAt">Its absolute end, in UTC.</param>
/// <param name="LastUsedAt">When it last signed in or refreshed, in UTC.</param>
/// <param name="RevokedAt">When it was ended early, or <c>null</c>.</param>
public sealed record SignIn(
    Guid Id,
    Guid AccountId,
    Guid DeviceId,
    Guid? ProfileId,
    SignInKind Kind,
    DateTimeOffset CreatedAt,
    DateTimeOffset ExpiresAt,
    DateTimeOffset LastUsedAt,
    DateTimeOffset? RevokedAt = null);
