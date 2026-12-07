// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.AspNetCore.Diagnostics.HealthChecks;

namespace Stratos.MediaServer.Health;

/// <summary>Registers and maps the health endpoints: <c>/health/live</c> and <c>/health/ready</c>.</summary>
internal static class HealthExtensions
{
    private const string ReadyTag = "ready";

    /// <summary>Registers the readiness checks (database reachable, migrations done; FFmpeg and ICU are degraded, not failed, when missing).</summary>
    /// <param name="services">The service collection to add to.</param>
    /// <returns><paramref name="services"/>, for chaining.</returns>
    public static IServiceCollection AddStratosHealth(this IServiceCollection services)
    {
        services.AddSingleton<MigrationState>();
        services.AddHealthChecks()
            .AddCheck<DatabaseHealthCheck>("database", tags: [ReadyTag])
            .AddCheck<MigrationsHealthCheck>("migrations", tags: [ReadyTag])
            .AddCheck<FfmpegHealthCheck>("ffmpeg", tags: [ReadyTag])
            .AddCheck<IcuHealthCheck>("icu", tags: [ReadyTag]);
        services.AddHostedService<FfmpegStartupService>();
        return services;
    }

    /// <summary>
    /// Maps the endpoints, which need no sign-in. <c>live</c> only proves the process answers; <c>ready</c> runs the
    /// checks and answers 503 until they pass.
    /// </summary>
    /// <param name="app">The route builder of the host.</param>
    /// <returns><paramref name="app"/>, for chaining.</returns>
    public static IEndpointRouteBuilder MapStratosHealth(this IEndpointRouteBuilder app)
    {
        app.MapHealthChecks("/health/live", new HealthCheckOptions { Predicate = _ => false });
        app.MapHealthChecks("/health/ready", new HealthCheckOptions { Predicate = check => check.Tags.Contains(ReadyTag) });
        return app;
    }
}
