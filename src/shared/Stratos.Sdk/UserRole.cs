// SPDX-License-Identifier: MIT
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Text.Json.Serialization;
using Stratos.Sdk.Serialization;

namespace Stratos.Sdk;

/// <summary>
/// What a signed-in user may manage. Carried in the <c>role</c> claim of the access token.
/// </summary>
/// <remarks>
/// <para>
/// An account is a household, and each account has its own profiles (DECISIONS.md D-14). The role says
/// how far the user's management rights reach: the whole server, their own account, or nothing.
/// </para>
/// <para>
/// A role never widens what content is visible. Content access is decided on the server by the
/// account's library access and the profile's rating rules (DECISIONS.md D-13).
/// </para>
/// <para>Serialized to JSON as a camelCase string (<c>"serverAdmin"</c>), never as a number.</para>
/// </remarks>
[JsonConverter(typeof(CamelCaseEnumConverter<UserRole>))]
public enum UserRole
{
    /// <summary>
    /// Manages the server: libraries, settings, plugins, accounts, and invites. Also has every
    /// <see cref="AccountAdmin"/> right inside their own account.
    /// </summary>
    ServerAdmin,

    /// <summary>
    /// Manages one account (household): its profiles, PINs, rating groups, and allow and block lists.
    /// Has no access to server settings.
    /// </summary>
    AccountAdmin,

    /// <summary>Browses and plays media. Manages nothing.</summary>
    Viewer,
}
