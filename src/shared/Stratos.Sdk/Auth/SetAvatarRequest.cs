// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Sdk.Auth;

/// <summary>The body of the call that changes a profile's avatar.</summary>
/// <param name="AvatarKey">The key of a built-in avatar, as listed by <c>GET /api/v1/avatars</c>.</param>
public sealed record SetAvatarRequest(string AvatarKey);
