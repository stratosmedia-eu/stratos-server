// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Stratos.Core.Storage.Commands;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.ServerInfo;
using Stratos.MediaServer.Setup;
using Stratos.MediaServer.Transcoding;
using Stratos.Plugin.Abstractions.Jobs;
using Stratos.Sdk.Jobs;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>Maps <c>/api/v1/system</c>: information about the server itself, and checks an admin runs on it.</summary>
internal static class SystemEndpoints
{
    /// <summary>Maps the system endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapSystemEndpoints(this RouteGroupBuilder api)
    {
        var system = api.MapGroup("/system");

        // Public by design: a client has to identify the server before it can sign in.
        // It also says whether the server waits for its first-run setup, which is how a client picks its first screen.
        system.MapGet("/info", GetInfoAsync)
            .AllowAnonymous()
            .WithTags("System")
            .WithSummary("Get server information")
            .WithDescription("Identifies the server (name, version, public key), lists the addresses it can be reached at (the home-network ones only for a caller on that network), and says whether it still waits for its first-run setup. Public, because a client has to identify the server before it can sign in.")
            .Produces<ServerInfoDto>(StatusCodes.Status200OK);

        // Public by design: a client picks its features (and its sign-in screen) before it signs in, and the list names no secret.
        system.MapGet("/capabilities", (CapabilitiesQuery query) => Results.Ok(query.Get()))
            .AllowAnonymous()
            .WithTags("System")
            .WithSummary("List the server's capabilities")
            .WithDescription("The names of the features this server has switched on (hls.fmp4, subtitles.webvtt, ...), sorted. Clients check for a name, never for a version: a missing name means the feature is not there. Public, because a client needs it before it signs in.")
            .Produces<CapabilitiesDto>(StatusCodes.Status200OK);

        // For server admins: it makes the server connect to an address the caller names, with the caller's credentials.
        system.MapPost("/storage/test", TestStorageAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithTags("System")
            .WithSummary("Test a storage connection")
            .WithDescription("Makes the server connect to the storage address in the request and reports whether it worked. For server admins.")
            .Produces<StorageTestResponse>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        // For server admins: the folder picker of SSM. It lists folders only, but any folder the server's account can read.
        system.MapGet("/directories", ListDirectoriesAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithTags("System")
            .WithSummary("List the server's folders")
            .WithDescription("The folders inside one folder of the server (path; empty for the top), for choosing a library root. Folders only, never files. For server admins.")
            .Produces<DirectoryListingDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden)
            .ProducesProblem(StatusCodes.Status404NotFound);

        system.MapGet("/transcoding", (TranscodingCapabilityProbe probe) => Results.Ok(probe.Get()))
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithTags("System")
            .WithSummary("Get the server's FFmpeg transcoding capabilities")
            .WithDescription("Lists the FFmpeg version and the software and hardware codecs that passed the server's transcoding probes. For server admins.")
            .Produces<Stratos.Sdk.Server.TranscodingCapabilitiesDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);

        system.MapPost("/transcoding/probe", QueueTranscodingProbeAsync)
            .RequireAuthorization(AuthPolicies.ServerAdmin).OnAdminListener()
            .WithTags("System")
            .WithSummary("Queue a fresh FFmpeg transcoding capability probe")
            .WithDescription("Queues a background probe and returns immediately. For server admins.")
            .Produces(StatusCodes.Status202Accepted)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }

    private static async Task<IResult> ListDirectoriesAsync(IDirectoryBrowser browser, CancellationToken cancellationToken, string? path = null) =>
        (await browser.ListAsync(path, cancellationToken)).ToHttpResult();

    private static async Task<IResult> GetInfoAsync(HttpContext context, ServerInfoQuery query, SetupState setup, CancellationToken cancellationToken) =>
        Results.Ok(query.Get(RequestOrigin.IsLocalNetwork(context)) with { SetupRequired = await setup.IsRequiredAsync(cancellationToken) ? true : null });

    private static async Task<IResult> TestStorageAsync(StorageTestRequest request, TestStorageHandler handler, CancellationToken cancellationToken) =>
        (await handler.HandleAsync(request, cancellationToken)).ToHttpResult();

    private static async Task<IResult> QueueTranscodingProbeAsync(IBackgroundJobQueue queue, CancellationToken cancellationToken)
    {
        await queue.EnqueueAsync(new BackgroundJobRequest(TranscodingProbeJobHandler.JobKind, Priority: BackgroundJobPriority.High), cancellationToken).ConfigureAwait(false);
        return Results.Accepted();
    }
}
