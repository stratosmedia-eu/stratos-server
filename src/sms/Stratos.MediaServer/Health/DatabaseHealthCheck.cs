// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using Stratos.Core.Database;

namespace Stratos.MediaServer.Health;

/// <summary>Healthy when a connection to the database can be opened.</summary>
/// <param name="connections">The connection factory of the active provider.</param>
internal sealed class DatabaseHealthCheck(IDbConnectionFactory connections) : IHealthCheck
{
    /// <inheritdoc/>
    public async Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        try
        {
            await using var connection = await connections.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
            return HealthCheckResult.Healthy("The database is reachable.");
        }
        catch (DbException exception)
        {
            // The description reaches the log, not the response: a connection error can name the server.
            return HealthCheckResult.Unhealthy("The database is not reachable.", exception);
        }
    }
}
