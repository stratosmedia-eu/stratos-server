// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Npgsql;
using Stratos.Core.Database;

namespace Stratos.Database.Postgres;

/// <summary>Opens pooled PostgreSQL connections from the server's <see cref="NpgsqlDataSource"/>.</summary>
/// <param name="dataSource">The data source that owns the connection pool.</param>
internal sealed class PostgresConnectionFactory(NpgsqlDataSource dataSource) : IDbConnectionFactory
{
    /// <inheritdoc/>
    public async Task<DbConnection> CreateConnectionAsync(CancellationToken cancellationToken = default) =>
        await dataSource.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
}
