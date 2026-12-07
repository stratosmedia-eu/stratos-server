// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.MediaServer.Security;

namespace Stratos.MediaServer.Http;

/// <summary>Registers and applies the error handling of the API: Problem Details for every failure.</summary>
internal static class ErrorHandlingExtensions
{
    /// <summary>
    /// Registers the global exception handler and the Problem Details service that fills in the trace id and
    /// the problem type of responses the framework produces itself (an unknown route, a wrong method).
    /// </summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosErrorHandling(this IServiceCollection services)
    {
        services.AddExceptionHandler<GlobalExceptionHandler>();
        services.AddProblemDetails(options => options.CustomizeProblemDetails = context =>
        {
            var problem = context.ProblemDetails;
            problem.Extensions["traceId"] = ProblemResult.GetTraceId(context.HttpContext);

            // Keep a type that ProblemResult chose; replace only what the framework put there as its default.
            var frameworkDefault = problem.Type is null or "about:blank"
                || problem.Type.StartsWith("https://tools.ietf.org/", StringComparison.Ordinal);
            if (frameworkDefault && problem.Status is { } status)
            {
                problem.Type = ProblemTypeMap.ForStatus(status);
            }
        });
        return services;
    }

    /// <summary>Adds the exception handler and the status-code pages to the pipeline. Call it first.</summary>
    /// <param name="app">The application.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IApplicationBuilder UseStratosErrorHandling(this IApplicationBuilder app)
    {
        app.UseExceptionHandler();
        app.UseStatusCodePages(static async context =>
        {
            var http = context.HttpContext;

            // A path no endpoint answers gets the one plain 404 of every port, without a framework name (SEC-08.1). Not a
            // catch-all endpoint: that would take part in routing and win over a real route that a matcher policy turned
            // down, such as a POST without a Content-Type to a route with an optional body.
            if (http.Response.StatusCode == StatusCodes.Status404NotFound && http.GetEndpoint() is null)
            {
                await PlainNotFound.WriteAsync(http).ConfigureAwait(false);
                return;
            }

            await http.RequestServices.GetRequiredService<IProblemDetailsService>()
                .TryWriteAsync(new ProblemDetailsContext { HttpContext = http, ProblemDetails = { Status = http.Response.StatusCode } })
                .ConfigureAwait(false);
        });
        return app;
    }
}
