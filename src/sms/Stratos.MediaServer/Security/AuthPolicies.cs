// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Authorization;
using Stratos.MediaServer.Identity.Tokens;

namespace Stratos.MediaServer.Security;

/// <summary>
/// The authorization policies of the native API (AUTH-05.1, DECISIONS.md D-16 "Roles in v1"). The role comes from the
/// access token, which carries the role of the profile chosen on the device.
/// </summary>
internal static class AuthPolicies
{
    /// <summary>Manages the server: libraries, settings, plugins, accounts. Only an account admin of the server-admin account.</summary>
    public const string ServerAdmin = "serverAdmin";

    /// <summary>Manages one account: its profiles, PINs, and (later) rating groups. An account admin, or a server admin.</summary>
    public const string AccountAdmin = "accountAdmin";

    /// <summary>Browses and plays: any signed-in device that has chosen a profile.</summary>
    public const string Viewer = "viewer";

    /// <summary>Adds the three policies.</summary>
    /// <param name="options">The authorization options.</param>
    public static void Add(AuthorizationOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        options.AddPolicy(ServerAdmin, policy => policy.RequireAuthenticatedUser().RequireClaim(StratosClaims.Role, "serverAdmin"));
        options.AddPolicy(AccountAdmin, policy => policy.RequireAuthenticatedUser().RequireClaim(StratosClaims.Role, "serverAdmin", "accountAdmin"));
        options.AddPolicy(Viewer, policy => policy.RequireAuthenticatedUser().RequireClaim(StratosClaims.Profile));
    }
}
