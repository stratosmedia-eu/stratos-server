// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Net;

namespace Stratos.Plugin.JellyfinCompat.Auth;

/// <summary>
/// Decides whether a compat request gets an administrator's answer (every user, the system information): only a server admin
/// calling from where the administration port would let them in (D-37, ADMNET-01g.1). The compat port is reachable from
/// anywhere the media port is, so the role alone is not enough.
/// </summary>
internal static class CompatAdminView
{
    /// <summary>Tells whether the request gets the administrator's answer.</summary>
    /// <param name="context">The request, with the host's <see cref="CallerOrigin"/> feature.</param>
    /// <param name="user">The signed-in user.</param>
    /// <returns><c>true</c> for a server admin on the home network; <c>false</c> otherwise, also when the host gives no rule.</returns>
    public static bool IsAllowed(HttpContext context, ClaimsPrincipal user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return IsAllowed(context, user.FindFirstValue(CompatClaims.Role) == "serverAdmin");
    }

    /// <summary>Tells whether a request of a user with the given role gets the administrator's answer.</summary>
    /// <param name="context">The request, with the host's <see cref="CallerOrigin"/> feature.</param>
    /// <param name="isServerAdmin">Whether the user is a server admin.</param>
    /// <returns><c>true</c> for a server admin on the home network; <c>false</c> otherwise, also when the host gives no rule.</returns>
    public static bool IsAllowed(HttpContext context, bool isServerAdmin)
    {
        ArgumentNullException.ThrowIfNull(context);

        return isServerAdmin
            && context.RequestServices.GetService<IAdminNetworkRule>() is { } rule
            && rule.IsAdminNetwork(context.Features.Get<CallerOrigin>() ?? CallerOrigin.Unknown);
    }
}
