// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Options;
using Stratos.Core.Database;

namespace Stratos.Database.Sqlite;

/// <summary>Opens connections to the server's SQLite file. The driver pools them.</summary>
/// <param name="options">The database options that hold the connection string.</param>
internal sealed class SqliteConnectionFactory(IOptions<DatabaseOptions> options) : IDbConnectionFactory, IDisposable
{
    private readonly Lock _gate = new();
    private bool _prepared;

    /// <inheritdoc/>
    public async Task<DbConnection> CreateConnectionAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var connectionString = options.Value.ConnectionString;
        Prepare(connectionString);
        return await SqliteConnections.OpenAsync(connectionString, cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Closes the pooled connections, which releases the database file.</summary>
    public void Dispose() => SqliteConnection.ClearAllPools();

    private void Prepare(string connectionString)
    {
        lock (_gate)
        {
            if (!_prepared)
            {
                SqliteDatabaseFile.Prepare(connectionString);
                _prepared = true;
            }
        }
    }
}
