// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Invites;

/// <summary>Answer to <c>POST /api/v1/invites/redeem</c>.</summary>
/// <param name="AccountId">The new account.</param>
/// <param name="ProfileId">Its first profile, the account admin.</param>
public sealed record InviteRedeemedDto(Guid AccountId, Guid ProfileId);
