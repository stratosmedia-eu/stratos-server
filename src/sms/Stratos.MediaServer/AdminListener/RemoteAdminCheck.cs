// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Stratos.Core.Audit;
using Stratos.Core.Net;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Network;

namespace Stratos.MediaServer.AdminListener;

/// <summary>
/// The last two locks of remote administration (D-37), once the caller is signed in: a request on the administration
/// port from outside the home network passes only when the admin app's switch is on and the caller is a server admin
/// whose sign-in passed a second factor. Everything else gets 404, like any other outside caller. The first request
/// of each such sign-in is an audit event, and so is the first refused request of a signed-in caller (ADMNET-01g.4);
/// refused requests without a sign-in are not recorded, so scanners cannot fill the trail.
/// </summary>
/// <param name="next">The rest of the pipeline.</param>
/// <param name="options">The administration options, for the port and the configuration lock.</param>
internal sealed class RemoteAdminCheck(RequestDelegate next, IOptions<AdminListenerOptions> options)
{
    // Sign-ins whose remote administration (allowed or refused) is already in the audit trail, for this run of the server.
    // Bounded: past the limit the memory starts again, which at worst records a sign-in twice.
    private const int MaxRemembered = 10_000;

    private readonly ConcurrentDictionary<string, byte> _audited = new(StringComparer.Ordinal);

    private readonly ConcurrentDictionary<string, byte> _refused = new(StringComparer.Ordinal);

    /// <summary>Lets the request through, or ends it with an empty 404.</summary>
    /// <param name="context">The request, after authentication.</param>
    /// <param name="remoteSwitch">The admin app's switch.</param>
    /// <param name="audit">The audit trail.</param>
    /// <returns>A task that completes when the request is handled.</returns>
    public async Task InvokeAsync(HttpContext context, RemoteAdminSwitch remoteSwitch, IAuditWriter audit)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(remoteSwitch);
        ArgumentNullException.ThrowIfNull(audit);

        var admin = options.Value;
        var caller = RequestOrigin.GetCaller(context);
        if (context.Connection.LocalPort != admin.HttpPort || AdminListenerGate.IsHomeNetwork(caller, admin))
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        var user = context.User;
        var refusal = !admin.AllowRemote ? "remoteNotAllowed"
            : !IsServerAdminWithSecondFactor(user) ? "notServerAdminWithSecondFactor"
            : !await remoteSwitch.IsOnAsync(context.RequestAborted).ConfigureAwait(false) ? "switchOff"
            : null;
        if (refusal is not null)
        {
            if (user.Identity?.IsAuthenticated == true && FirstTime(_refused, user))
            {
                await WriteAsync(audit, user, caller, AuditResult.Denied, refusal, context.RequestAborted).ConfigureAwait(false);
            }

            await Stratos.MediaServer.Security.PlainNotFound.WriteAsync(context).ConfigureAwait(false);
            return;
        }

        if (FirstTime(_audited, user))
        {
            await WriteAsync(audit, user, caller, AuditResult.Success, null, context.RequestAborted).ConfigureAwait(false);
        }

        await next(context).ConfigureAwait(false);
    }

    private static bool FirstTime(ConcurrentDictionary<string, byte> seen, ClaimsPrincipal user)
    {
        if (user.FindFirstValue(StratosClaims.Session) is not { } signIn)
        {
            return false;
        }

        if (seen.Count >= MaxRemembered)
        {
            seen.Clear();
        }

        return seen.TryAdd(signIn, 0);
    }

    private static Task<bool> WriteAsync(IAuditWriter audit, ClaimsPrincipal user, CallerOrigin caller, AuditResult result, string? reason, CancellationToken cancellationToken) =>
        audit.WriteAsync(
            AuditTrail.Basic,
            AuditEventTypes.RemoteAdminSignIn,
            result,
            AuditActorKind.User,
            new AuditWriteOptions
            {
                ReasonCode = reason,
                ActorId = Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId) ? accountId : null,
                SubjectType = "signIn",
                SubjectId = Guid.TryParse(user.FindFirstValue(StratosClaims.Session), out var signInId) ? signInId : null,
                SourceIp = AuditIp.Truncate(caller.Address),
            },
            cancellationToken);

    private static bool IsServerAdminWithSecondFactor(ClaimsPrincipal user) =>
        user.Identity?.IsAuthenticated == true
        && user.HasClaim(StratosClaims.Role, "serverAdmin")
        && user.HasClaim(StratosClaims.AuthenticationMethods, StratosClaims.SecondFactorMethod);
}
