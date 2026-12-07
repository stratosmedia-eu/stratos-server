// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Database;
using Stratos.Core.Database.Migrations;
using Stratos.Core.Database.Testing;
using Stratos.Database.Sqlite.TypeHandlers;

[assembly: AssemblyFixture(typeof(Stratos.Database.Sqlite.Tests.SqliteFixture))]

namespace Stratos.Database.Sqlite.Tests;

/// <summary>
/// Gives the tests of this assembly empty SQLite databases: one new file per call in a folder under the
/// temp directory, deleted when the assembly's tests are done. SQLite runs in the test process, so these
/// tests need no Docker and no server and are never skipped (testing.md). It is also what the provider
/// contract suites run against (<see cref="DatabaseFixture"/>).
/// </summary>
public sealed class SqliteFixture : DatabaseFixture, IDisposable
{
    /// <summary>Gets the folder that holds this run's database files.</summary>
    public string Folder { get; } = Path.Combine(Path.GetTempPath(), "stratos-tests", $"sqlite-{Guid.CreateVersion7():N}");

    /// <inheritdoc/>
    public override bool NamesForeignKeys => false;

    /// <inheritdoc/>
    public void Dispose()
    {
        // Pooled connections keep the files open.
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }

    /// <inheritdoc/>
    public override IMigrationProvider CreateMigrationProvider() => new SqliteMigrationProvider();

    /// <inheritdoc/>
    public override Task<string> CreateDatabaseAsync(CancellationToken cancellationToken) =>
        Task.FromResult(CreateDatabase());

    /// <summary>Makes up the connection string of a database file that does not exist yet; SQLite creates it on first use.</summary>
    /// <returns>The connection string.</returns>
    public string CreateDatabase() =>
        new SqliteConnectionStringBuilder { DataSource = Path.Combine(Folder, $"{Guid.CreateVersion7():N}.db") }.ConnectionString;

    /// <inheritdoc/>
    public override IServiceProvider CreateServices(string connectionString) =>
        new ServiceCollection()
            .AddSingleton(Options.Create(new DatabaseOptions { Provider = SqliteDatabase.ProviderName, ConnectionString = connectionString }))
            .AddStratosSqlite()
            .BuildServiceProvider();

    /// <inheritdoc/>
    public override async Task<DbConnection> OpenConnectionAsync(string connectionString, CancellationToken cancellationToken)
    {
        DapperConventions.Apply();
        SqliteTypeHandlers.Register();
        SqliteDatabaseFile.Prepare(connectionString);
        return await SqliteConnections.OpenAsync(connectionString, cancellationToken);
    }

    /// <inheritdoc/>
    public override async Task<IReadOnlyList<string>> GetTableNamesAsync(DbConnection connection, CancellationToken cancellationToken) =>
    [
        // The title search index (VID-05, migration 0018) and its shadow tables are no part of the data model: PostgreSQL has an index there.
        .. await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT name FROM sqlite_schema WHERE type = 'table' AND name NOT LIKE 'sqlite_%' AND name NOT LIKE 'media_items_title_fts%'",
            cancellationToken: cancellationToken)),
    ];

    /// <inheritdoc/>
    public override async Task<IReadOnlyList<SchemaColumn>> GetColumnsAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        const string Sql = """
            SELECT tables.name AS table_name, columns.name AS column_name, (columns."notnull" = 0) AS is_nullable
            FROM sqlite_schema AS tables
            JOIN pragma_table_info(tables.name) AS columns
            WHERE tables.type = 'table' AND tables.name NOT LIKE 'sqlite_%' AND tables.name NOT LIKE 'media_items_title_fts%'
            """;
        return [.. await connection.QueryAsync<SchemaColumn>(new CommandDefinition(Sql, cancellationToken: cancellationToken))];
    }

    /// <inheritdoc/>
    public override async Task<ConstraintViolation?> ReadViolationAsync(DbException exception, DbConnection connection, CancellationToken cancellationToken)
    {
        if (exception is not SqliteException sqliteException
            || await SqliteViolation.ReadAsync(sqliteException, connection, cancellationToken) is not { } violation)
        {
            return null;
        }

        var kind = violation.Kind switch
        {
            SqliteViolationKind.Unique => ViolationKind.Unique,
            SqliteViolationKind.ForeignKey => ViolationKind.ForeignKey,
            SqliteViolationKind.Check => ViolationKind.Check,
            _ => ViolationKind.NotNull,
        };
        return new(kind, violation.Constraint);
    }
}
