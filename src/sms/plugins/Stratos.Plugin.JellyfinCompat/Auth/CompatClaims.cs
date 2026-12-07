// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

namespace Stratos.Plugin.JellyfinCompat.Auth;

/// <summary>The claims of a signed-in Jellyfin app. The same names as the native access token's, so a role check reads alike.</summary>
internal static class CompatClaims
{
    /// <summary>The account.</summary>
    public const string Account = "sub";

    /// <summary>The profile, the Jellyfin user.</summary>
    public const string Profile = "profile";

    /// <summary>The profile's name.</summary>
    public const string ProfileName = "name";

    /// <summary>The profile's role (<c>serverAdmin</c>, <c>accountAdmin</c>, <c>viewer</c>).</summary>
    public const string Role = "role";

    /// <summary>The sign-in.</summary>
    public const string SignIn = "sid";
}
