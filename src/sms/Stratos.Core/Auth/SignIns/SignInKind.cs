// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Core.Auth.SignIns;

/// <summary>How a sign-in authenticates its requests (DECISIONS.md D-16).</summary>
public enum SignInKind
{
    /// <summary>A Stratos app: short access tokens and rotating refresh tokens.</summary>
    Native,

    /// <summary>A Jellyfin app on the compatible API: one opaque token, valid while it is used (AUTH-04.8).</summary>
    Compat,
}
