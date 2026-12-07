// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Sdk;

namespace Stratos.Core.Accounts;

/// <summary>The one rule for what a profile may manage (DECISIONS.md D-16, "Roles in v1").</summary>
public static class ProfileRoles
{
    /// <summary>Gets the role of a profile.</summary>
    /// <param name="accountIsServerAdmin">Whether the profile's account manages the server.</param>
    /// <param name="profileIsAccountAdmin">Whether the profile may manage its account.</param>
    /// <returns>
    /// <see cref="UserRole.ServerAdmin"/> for an account admin of a server-admin account, <see cref="UserRole.AccountAdmin"/>
    /// for any other account admin, otherwise <see cref="UserRole.Viewer"/>: a child in the server owner's household
    /// manages nothing.
    /// </returns>
    public static UserRole For(bool accountIsServerAdmin, bool profileIsAccountAdmin) =>
        !profileIsAccountAdmin ? UserRole.Viewer
        : accountIsServerAdmin ? UserRole.ServerAdmin
        : UserRole.AccountAdmin;
}
