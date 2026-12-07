// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.MediaServer.Identity.Tokens;

/// <summary>A signed access token and the moment it stops being valid.</summary>
/// <param name="Token">The compact JWS: <c>header.payload.signature</c>.</param>
/// <param name="ExpiresAt">The expiry in UTC.</param>
internal readonly record struct IssuedAccessToken(string Token, DateTimeOffset ExpiresAt);
