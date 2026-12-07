// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using System.Text.Json;
using Stratos.Core.Accounts;
using Stratos.Core.Audit;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps the profile limit per account (GAPS #44) for server admins.</summary>
internal static class ProfileLimitSettingEndpoints
{
    /// <summary>Maps the profile-limit setting endpoint below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapProfileLimitSettingEndpoints(this RouteGroupBuilder api)
    {
        var settings = api.MapGroup("/system/settings/profile-limit")
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin)
            .OnAdminListener();

        settings.MapGet("/", async (ProfileLimitSetting limit, CancellationToken cancellationToken) =>
                Results.Ok(new ProfileLimitSettingDto(await limit.GetAsync(cancellationToken))))
            .WithSummary("Read the most profiles an account may have")
            .Produces<ProfileLimitSettingDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        settings.MapPut("/", async (ProfileLimitSettingDto request, ProfileLimitSetting limit, ClaimsPrincipal user, IAuditWriter audit, TimeProvider clock, CancellationToken cancellationToken) =>
            {
                var stored = await limit.SetAsync(request.MaxProfiles, clock.GetUtcNow(), cancellationToken);
                if (stored.IsSuccess)
                {
                    await audit.WriteAsync(
                        AuditTrail.Basic,
                        AuditEventTypes.SettingChanged,
                        AuditResult.Success,
                        AuditActorKind.User,
                        new AuditWriteOptions
                        {
                            ActorId = Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId) ? accountId : null,
                            SubjectType = "setting",
                            DetailsJson = JsonSerializer.Serialize(new { key = ProfileLimitSetting.Key, maxProfiles = stored.Value }),
                        },
                        cancellationToken);
                }

                return stored.ToHttpResult(value => Results.Ok(new ProfileLimitSettingDto(value)));
            })
            .WithSummary("Change the most profiles an account may have")
            .Produces<ProfileLimitSettingDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        return api;
    }
}
