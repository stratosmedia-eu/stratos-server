// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>
/// The details of a profile as an account admin sets them: every value is replaced. The PIN has its own call.
/// </summary>
/// <param name="Name">The display name; unique inside the account.</param>
/// <param name="IsKid">Whether this is a child's profile.</param>
/// <param name="IsAccountAdmin">Whether the profile may manage the account. Never together with <paramref name="IsKid"/>.</param>
/// <param name="Language">The profile's language tag; omitted to follow the server's language.</param>
public sealed record UpdateProfileRequest(string Name, bool IsKid, bool IsAccountAdmin, string? Language = null);
