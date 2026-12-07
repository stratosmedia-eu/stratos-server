// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Store;
using Stratos.Sdk.Store;

namespace Stratos.Database.Postgres.Store;

/// <summary>The Postgres implementation of <see cref="IInstalledPackageQueries"/>.</summary>
/// <param name="db">Opens the connections.</param>
internal sealed class InstalledPackageQueries(IDbConnectionFactory db) : IInstalledPackageQueries
{
    /// <inheritdoc/>
    public async Task<IReadOnlyList<InstalledPackage>> ListAsync(CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<(string AppId, string Version, Guid StoreId)>(new CommandDefinition(
            "SELECT app_id, version, store_id FROM installed_apps ORDER BY app_id", cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => new InstalledPackage(PackageKind.App, row.AppId, row.Version, row.StoreId))];
    }
}
