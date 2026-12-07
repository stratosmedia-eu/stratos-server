// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using System.Text.Json;
using Stratos.Core.Audit;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/system/blocks</c> (SEC-08.3): the temporary blocks of scanners, for server admins on the administration port.</summary>
internal static class ScannerBlockEndpoints
{
    /// <summary>Maps the endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapScannerBlockEndpoints(this RouteGroupBuilder api)
    {
        var group = api.MapGroup("/system/blocks").WithTags("System").RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        group.MapGet("/", (ScannerBlockList blocks) => Results.Ok(blocks.List().Select(each => new ScannerBlockDto(each.Id, each.Reason, each.BlockedAt, each.ExpiresAt))))
            .WithSummary("List the temporary blocks")
            .WithDescription("Callers outside the home network that hit a scanner trap or the sign-in rate limit. The list holds no address, only a short identifier; it lives in memory and ends with a restart.")
            .Produces<IEnumerable<ScannerBlockDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapDelete("/", (ScannerBlockList blocks) =>
            {
                blocks.ClearAll();
                return Results.NoContent();
            })
            .WithSummary("Clear every block")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        group.MapDelete("/{id}", (string id, ScannerBlockList blocks) => blocks.Clear(id) ? Results.NoContent() : Results.Problem(statusCode: StatusCodes.Status404NotFound, title: "Block not found"))
            .WithSummary("Clear one block")
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        var settings = api.MapGroup("/system/scanner-settings").WithTags("System").RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener();
        settings.MapGet("/", async (ScannerSettings current, CancellationToken cancellationToken) =>
            {
                await current.EnsureLoadedAsync(cancellationToken);
                return Results.Ok(new ScannerSettingsDto(current.Enabled, current.BlockDays));
            })
            .WithSummary("Read the scanner trap settings")
            .Produces<ScannerSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        settings.MapPut("/", async (SetScannerSettingsRequest request, ScannerSettings current, ClaimsPrincipal user, IAuditWriter audit, CancellationToken cancellationToken) =>
            {
                if (request.Enabled is not { } enabled)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["enabled"] = ["enabled is required."] });
                }

                if (request.BlockDays is not { } blockDays)
                {
                    return Results.ValidationProblem(new Dictionary<string, string[]> { ["blockDays"] = ["blockDays is required."] });
                }

                var valid = ScannerSettings.Validate(blockDays);
                if (valid.IsFailure)
                {
                    return ProblemResult.From(valid.Error);
                }

                await current.SetAsync(enabled, valid.Value, cancellationToken);
                await audit.WriteAsync(
                    AuditTrail.Basic,
                    AuditEventTypes.SettingChanged,
                    AuditResult.Success,
                    AuditActorKind.User,
                    new AuditWriteOptions
                    {
                        ActorId = Guid.TryParse(user.FindFirstValue(StratosClaims.Subject), out var accountId) ? accountId : null,
                        SubjectType = "setting",
                        DetailsJson = JsonSerializer.Serialize(new { key = ScannerSettings.EnabledKey, enabled, blockDays = valid.Value }),
                    },
                    cancellationToken);
                return Results.Ok(new ScannerSettingsDto(current.Enabled, current.BlockDays));
            })
            .WithSummary("Change the scanner trap settings")
            .WithDescription("Switches the traps and temporary blocks on or off and sets how many days a trapped caller stays blocked (0 to 9999; 0 = until removed).")
            .Produces<ScannerSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }
}
