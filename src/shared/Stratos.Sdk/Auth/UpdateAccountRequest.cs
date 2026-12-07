// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// What a server admin sets for an account. Body of <c>PUT /api/v1/accounts/{id}</c>: every value is replaced.
/// </summary>
/// <param name="IsHousehold">Whether this is a household account (DECISIONS.md D-16).</param>
/// <param name="MaxConcurrentStreams">How many streams the account may play at the same time; 0 means no limit.</param>
/// <param name="RatingCountry">The two-letter country code of the account's rating system; omitted to follow the server's.</param>
/// <param name="AllowsRemoteSignIn">
/// Whether the account may sign in from outside the home network when the server admin has limited remote sign-in to
/// selected accounts; omitted means <c>false</c>.
/// </param>
public sealed record UpdateAccountRequest(bool IsHousehold, int MaxConcurrentStreams, string? RatingCountry = null, bool AllowsRemoteSignIn = false);
