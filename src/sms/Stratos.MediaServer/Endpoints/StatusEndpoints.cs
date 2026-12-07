// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Auth;
using Stratos.Core.Results;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Configuration;
using Stratos.MediaServer.Diagnostics;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Localization;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Status;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>GET /api/v1/system/status</c> and the <c>/status</c> page (ADM-04, D-30), and the admin's health and diagnostics routes (OPS-02).</summary>
internal static class StatusEndpoints
{
    /// <summary>Maps the status endpoint below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapStatusEndpoints(this RouteGroupBuilder api)
    {
        api.MapGet("/system/status", GetAsync)
            .WithTags("System")
            .WithSummary("What the server is doing now")
            .WithDescription("Streams, transcodes, background jobs and outside services. A server admin gets the details (who watches what); the home network without signing in gets counts only, while that switch is on; anyone else, and anyone from outside the home network unless remote access to the status is allowed, gets 404 (D-30).")
            .Produces<ServerStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status404NotFound);
        api.MapGet("/system/status", GetOnAdminListenerAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("What the server is doing now, in full, on the administration port (SSM-10.2)")
            .WithDescription("The same body as on the media port, always with the details, for a signed-in server admin. The administration listener already answers only the home network (D-37), so the switches of D-30 do not apply here.")
            .Produces<ServerStatusDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        api.MapGet("/system/resources", GetResourcesAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("Processor, memory, graphics cards and transcodes (SSM-10.2)")
            .WithDescription("Processor and memory use of the server process and its machine, the graphics cards the server could read (load, memory, encoder and decoder use; omitted when there are none), and the open transcodes split into hardware and software. Numbers only; read at most every few seconds. Server admins on the administration port.")
            .Produces<ServerResourcesDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        api.MapGet("/system/bandwidth", GetBandwidth)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("What the server sends to players now (SSM-10.2)")
            .WithDescription("Bytes per second over the last ten seconds: the total, direct play, and each open streaming session. Direct play is counted when a range has been sent, so it is approximate. Server admins on the administration port.")
            .Produces<ServerBandwidthDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        api.MapGet("/system/activity/history", GetHistoryAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("Plays and watch time per day (SSM-10.2)")
            .WithDescription("One entry per UTC day, oldest first, for the last 7 or 30 days (`days`, default 7). Numbers only: no titles, no names. Server admins on the administration port.")
            .Produces<PlayHistoryDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        api.MapGet("/system/activity/top", GetTopAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("Most played items and most active profiles (SSM-10.2)")
            .WithDescription("Over the last 7 or 30 days (`days`, default 7): up to ten items the signed-in profile may see (D-13) and up to ten profiles by watch time. Server admins on the administration port.")
            .Produces<TopActivityDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        api.MapGet("/system/status/settings", GetSettings)
            .WithTags("System")
            .WithSummary("Get the status visibility switches")
            .WithDescription("Returns the status visibility switches to a server admin on the administration listener.")
            .RequireAuthorization(AuthPolicies.ServerAdmin)
            .OnAdminListener()
            .Produces<StatusSettingsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        api.MapGet("/system/health", GetHealthAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("How well the server is doing (OPS-02)")
            .WithDescription("The parts of the server (database, migrations, FFmpeg, ICU, storage, jobs, relay) with a state each, free space of the data and cache volumes, and job counts. States and numbers only; nothing is contacted and nothing leaves the server. Server admins on the administration port.")
            .Produces<ServerHealthDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        api.MapGet("/system/diagnostics", DownloadDiagnosticsAsync)
            .WithTags("System")
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithSummary("Download the diagnostics bundle (OPS-02, ADM-02)")
            .WithDescription("A zip with the system summary, the effective settings (secrets masked, folders replaced) and the tail of the newest logs. No keys, passwords, tokens, database or watch history. The admin downloads it and decides who gets it; the server sends it nowhere.")
            .Produces(StatusCodes.Status200OK, contentType: "application/zip")
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }

    private static readonly Error PeriodInvalid = Error.Validation("activity.period_invalid", "days must be 7 or 30.");

    /// <summary>Maps the <c>/status</c> page.</summary>
    /// <param name="app">The route builder of the host.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IEndpointRouteBuilder MapStatusPage(this IEndpointRouteBuilder app)
    {
        app.MapGet("/status", PageAsync).ExcludeFromDescription();
        return app;
    }

    private static StatusSettingsDto GetSettings(StatusOptions options) =>
        new(options.HomeNetworkCountsEnabled, options.RemoteAccessEnabled);

    private static StatusLevel LevelOf(HttpContext context, StatusOptions options) =>
        StatusAccess.Decide(context.User.HasClaim(StratosClaims.Role, "serverAdmin"), RequestOrigin.IsLocalNetwork(context), options);

    private static async Task<IResult> GetHealthAsync(HealthQuery query, CancellationToken cancellationToken) =>
        Results.Ok(await query.GetAsync(cancellationToken));

    private static async Task<IResult> DownloadDiagnosticsAsync(IServiceProvider services, TimeProvider time, CancellationToken cancellationToken)
    {
        var now = time.GetUtcNow();
        var buffer = new MemoryStream();
        await DiagnosticsBundle.WriteToAsync(services, buffer, now, cancellationToken);
        buffer.Position = 0;
        return Results.File(buffer, "application/zip", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"stratos-diagnostics-{now:yyyyMMdd-HHmmss}.zip"));
    }

    private static async Task<IResult> GetOnAdminListenerAsync(StatusQuery query, CancellationToken cancellationToken) =>
        Results.Ok(await query.GetAsync(includeDetails: true, includeNames: true, cancellationToken));

    private static async Task<IResult> GetResourcesAsync(ResourcesQuery query, CancellationToken cancellationToken) =>
        Results.Ok(await query.GetAsync(cancellationToken));

    private static IResult GetBandwidth(ResourcesQuery query) => Results.Ok(query.GetBandwidth());

    private static async Task<IResult> GetHistoryAsync(ActivityQuery query, CancellationToken cancellationToken, int days = 7) =>
        ActivityQuery.IsPeriod(days) ? Results.Ok(await query.GetHistoryAsync(days, cancellationToken)) : ProblemResult.From(PeriodInvalid);

    private static async Task<IResult> GetTopAsync(HttpContext context, ActivityQuery query, CancellationToken cancellationToken, int days = 7)
    {
        if (!ActivityQuery.IsPeriod(days))
        {
            return ProblemResult.From(PeriodInvalid);
        }

        return Guid.TryParse(context.User.FindFirst(StratosClaims.Profile)?.Value, out var profileId)
            ? Results.Ok(await query.GetTopAsync(days, profileId, cancellationToken))
            : ProblemResult.From(AuthErrors.InvalidToken);
    }

    private static async Task<IResult> GetAsync(HttpContext context, StatusOptions options, StatusQuery query, CancellationToken cancellationToken)
    {
        var level = LevelOf(context, options);
        return level == StatusLevel.Hidden
            ? Results.NotFound()
            : Results.Ok(await query.GetAsync(level == StatusLevel.Full, includeNames: false, cancellationToken));
    }

    private static async Task<IResult> PageAsync(HttpContext context, StatusOptions options, StatusQuery query, MessageCatalogue catalogue, CancellationToken cancellationToken)
    {
        var level = LevelOf(context, options);
        if (level == StatusLevel.Hidden)
        {
            return Results.NotFound();
        }

        context.Response.Headers.CacheControl = "no-store";
        var status = await query.GetAsync(level == StatusLevel.Full, includeNames: false, cancellationToken);
        var language = RequestLanguage.Choose(context.Request.Headers.AcceptLanguage, catalogue.Languages);
        return Results.Content(StatusPage.Render(status, catalogue, language), "text/html; charset=utf-8");
    }
}
