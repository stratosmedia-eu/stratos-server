// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Setup;
using Stratos.Core.Setup.Commands;
using Microsoft.Extensions.Options;
using Stratos.MediaServer.AdminListener;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Network;
using Stratos.MediaServer.Security;
using Stratos.MediaServer.Setup;
using Stratos.Sdk.Server;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// Maps <c>/api/v1/setup</c>: the first-run setup of a server that has no account yet (DECISIONS.md D-16). Once the
/// server has one, both routes answer 404 like any route that does not exist.
/// </summary>
internal static class SetupEndpoints
{
    /// <summary>The path of the setup API.</summary>
    public const string Prefix = ApiEndpoints.V1Prefix + "/setup";

    /// <summary>
    /// Makes everything below <see cref="Prefix"/> answer 404 once the server is set up, before routing looks at the
    /// request: a wrong method (405) or an unreadable body (400) would otherwise still show that the routes exist.
    /// While the server waits for its setup, a caller outside the home network gets 403 <see cref="SetupErrors.RemoteCaller"/>
    /// unless <see cref="SecurityOptions.AllowRemoteSetup"/> is on (NET1-04): a server exposed before it is claimed must
    /// not be claimed from the internet, setup code or not.
    /// </summary>
    /// <param name="app">The host.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IApplicationBuilder UseSetupGate(this IApplicationBuilder app) =>
        app.UseWhen(
            context => context.Request.Path.StartsWithSegments(Prefix, StringComparison.OrdinalIgnoreCase),
            branch => branch.Use(async (context, next) =>
            {
                if (await context.RequestServices.GetRequiredService<SetupState>().IsRequiredAsync(context.RequestAborted))
                {
                    if (!RequestOrigin.IsLocalNetwork(context)
                        && !context.RequestServices.GetRequiredService<IOptions<SecurityOptions>>().Value.AllowRemoteSetup)
                    {
                        await ProblemResult.From(SetupErrors.RemoteCaller).ExecuteAsync(context);
                        return;
                    }

                    await next(context);
                    return;
                }

                // After the setup, exactly what an unknown route answers (SEC-08): nothing says a setup ever existed.
                await PlainNotFound.WriteAsync(context);
            }));

    /// <summary>Maps the setup endpoints below <paramref name="api"/>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns><paramref name="api"/>, for chaining.</returns>
    public static RouteGroupBuilder MapSetupEndpoints(this RouteGroupBuilder api)
    {
        var setup = api.MapGroup("/setup");

        // Public by design: nobody can sign in to a server without accounts.
        setup.MapGet("/status", GetStatusAsync)
            .AllowAnonymous()
            .WithTags("Setup")
            .WithSummary("Get the setup status")
            .WithDescription("While the server has no account: whether this caller needs the setup code, until when the code works, and the server's clock. 404 once the server is set up.")
            .Produces<SetupStatusDto>(StatusCodes.Status200OK)
            .Produces(StatusCodes.Status404NotFound);
        setup.MapPost("/admin", CreateAdminAsync)
            .AllowAnonymous()
            .WithTags("Setup")
            .RequireRateLimiting(RateLimitPolicies.Auth)
            .WithSummary("Finish the first-run setup")
            .WithDescription("Stores the regional settings and creates the server admin. Callers that are not on the server's machine send the setup code. Works once; 404 once the server is set up.")
            .Produces<SetupAdminResponse>(StatusCodes.Status201Created)
            .Produces(StatusCodes.Status404NotFound)
            .ProducesProblem(StatusCodes.Status400BadRequest)
            .ProducesProblem(StatusCodes.Status409Conflict);
        return api;
    }

    private static async Task<IResult> GetStatusAsync(HttpContext context, SetupState state, SetupCode code, TimeProvider time, CancellationToken cancellationToken) =>
        await state.IsRequiredAsync(cancellationToken)
            ? Results.Ok(new SetupStatusDto(CodeRequired: !LocalCallerFilter.IsLocal(context), time.GetUtcNow(), code.ExpiresAt))
            : Results.NotFound();

    private static async Task<IResult> CreateAdminAsync(
        SetupAdminRequest request,
        HttpContext context,
        SetupState state,
        SetupCode code,
        CompleteSetupHandler handler,
        AdminPath adminPath,
        IOptions<AdminListenerOptions> adminOptions,
        CancellationToken cancellationToken)
    {
        // A server that is set up has no setup API: the answer is the one of a route that does not exist.
        if (!await state.IsRequiredAsync(cancellationToken))
        {
            return Results.NotFound();
        }

        if (!LocalCallerFilter.IsLocal(context))
        {
            // Whether the code has run out is no secret (the status says when), so the caller is told what to do.
            if (code.IsExpired)
            {
                return ProblemResult.From(SetupErrors.CodeExpired);
            }

            if (!code.Matches(request.SetupCode))
            {
                return ProblemResult.From(SetupErrors.CodeInvalid);
            }
        }

        // The admin chooses where the web admin lives (SEC-08.4); checked before the account exists, so a refused name loses nothing.
        // Without one (a Server Manager that does not ask yet) nothing is stored: /admin keeps serving until a path is chosen.
        string? chosen = null;
        if (request.AdminPath is not null)
        {
            var valid = adminPath.Check(request.AdminPath, adminOptions.Value.RefusedPaths);
            if (valid.IsFailure)
            {
                return ProblemResult.From(valid.Error);
            }

            chosen = valid.Value;
        }

        var result = await handler.HandleAsync(request, cancellationToken);
        if (result.IsSuccess)
        {
            code.Retire();
            if (chosen is not null)
            {
                await adminPath.SetAsync(chosen, cancellationToken);
                result = result.Value with { AdminPath = chosen };
            }
        }

        // Someone else finished the setup a moment earlier: for this caller the setup API is gone as well.
        return result.IsFailure && result.Error == SetupErrors.AlreadyCompleted
            ? Results.NotFound()
            : result.ToHttpResult(created => Results.Created($"{ApiEndpoints.V1Prefix}/accounts/{created.AccountId}", created));
    }
}
