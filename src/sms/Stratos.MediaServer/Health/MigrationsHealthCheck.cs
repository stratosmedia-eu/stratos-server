// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Diagnostics.HealthChecks;

namespace Stratos.MediaServer.Health;

/// <summary>Healthy once the start-up migrations have finished.</summary>
/// <param name="state">The migration state the host sets after migrating.</param>
internal sealed class MigrationsHealthCheck(MigrationState state) : IHealthCheck
{
    /// <inheritdoc/>
    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default) =>
        Task.FromResult(state.IsCompleted
            ? HealthCheckResult.Healthy("Migrations are done.")
            : HealthCheckResult.Unhealthy("Migrations have not finished."));
}
