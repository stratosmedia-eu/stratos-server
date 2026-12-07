// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Collections.Concurrent;
using System.Data.Common;
using Dapper;
using DotNet.Testcontainers.Builders;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Npgsql;
using Stratos.Core.Database;
using Stratos.Core.Database.Migrations;
using Stratos.Core.Database.Testing;
using Stratos.Database.Postgres.TypeHandlers;
using Testcontainers.PostgreSql;

[assembly: AssemblyFixture(typeof(Stratos.Database.Postgres.Tests.PostgresFixture))]

namespace Stratos.Database.Postgres.Tests;

/// <summary>
/// Gives the tests of this assembly empty PostgreSQL databases: from one Testcontainers container, or,
/// on a machine without Docker, from the server that <c>STRATOS_TEST_POSTGRES</c> names (testing.md).
/// It is also what the provider contract suites run against (<see cref="DatabaseFixture"/>).
/// </summary>
/// <remarks>
/// With neither, the tests that need a database are skipped with a message. In CI (<c>CI=true</c>) a
/// missing Docker daemon fails the run instead, so these tests can never be skipped silently there.
/// </remarks>
public sealed class PostgresFixture : DatabaseFixture, IAsyncLifetime
{
    /// <summary>The PostgreSQL image the provider is tested against.</summary>
    public const string Image = "postgres:17-alpine";

    /// <summary>The environment variable with the connection string of a test server.</summary>
    public const string ServerVariable = "STRATOS_TEST_POSTGRES";

    private readonly ConcurrentBag<string> _databases = [];
    private PostgreSqlContainer? _container;
    private string? _serverConnectionString;
    private string _unavailableReason = "The PostgreSQL test server did not start.";

    /// <inheritdoc/>
    public override bool NamesForeignKeys => true;

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        // A configured server wins: it needs no Docker and starts nothing.
        if (Environment.GetEnvironmentVariable(ServerVariable) is { Length: > 0 } configured)
        {
            _serverConnectionString = configured;
            return;
        }

        try
        {
            _container = new PostgreSqlBuilder(Image).Build();
            await _container.StartAsync();
            _serverConnectionString = _container.GetConnectionString();
        }
        catch (DockerUnavailableException) when (!IsCi())
        {
            _container = null;
            _unavailableReason = $"Needs Docker (Testcontainers) or a server in {ServerVariable}; this machine has neither.";
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_container is not null)
        {
            await _container.DisposeAsync();
            return;
        }

        if (_serverConnectionString is null)
        {
            return;
        }

        // A shared server keeps what a container would throw away, so the test databases are dropped here.
        // DROP DATABASE forces a checkpoint, which on a busy or remote server can take longer than Npgsql's default
        // 30 s command timeout (GAPS #140). Each drop therefore gets its own unpooled connection, a long command
        // timeout and a retry; one that still fails is reported at the end without stopping the others.
        NpgsqlConnection.ClearAllPools();
        var failures = new List<Exception>();
        foreach (var database in _databases)
        {
            try
            {
                await DropWithRetryAsync(database);
            }
            catch (Exception ex) when (ex is NpgsqlException or TimeoutException)
            {
                failures.Add(new InvalidOperationException($"Could not drop test database {database}.", ex));
            }
        }

        if (failures.Count > 0)
        {
            throw new AggregateException("Some throwaway PostgreSQL test databases were left behind.", failures);
        }
    }

    private async Task DropWithRetryAsync(string database)
    {
        var connectionString = new NpgsqlConnectionStringBuilder(_serverConnectionString!)
        {
            Pooling = false,
            CommandTimeout = 180,
            KeepAlive = 30,
        }.ConnectionString;

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await using var connection = new NpgsqlConnection(connectionString);
                await connection.OpenAsync();
                await DropAsync(connection, database);
                return;
            }
            catch (Exception ex) when (ex is NpgsqlException or TimeoutException && attempt < 3)
            {
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
    }

    // FORCE ends the test's own leftover connections, but refuses outright when another role's process is in the
    // database, such as an autovacuum worker. A plain DROP stops autovacuum itself and waits a little for the rest.
    private static async Task DropAsync(NpgsqlConnection connection, string database)
    {
        try
        {
            await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS {database} WITH (FORCE)", CancellationToken.None);
            return;
        }
        catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.InsufficientPrivilege)
        {
        }

        for (var attempt = 1; ; attempt++)
        {
            try
            {
                await ExecuteAsync(connection, $"DROP DATABASE IF EXISTS {database}", CancellationToken.None);
                return;
            }
            catch (PostgresException ex) when (ex.SqlState == PostgresErrorCodes.ObjectInUse && attempt < 5)
            {
                await Task.Delay(TimeSpan.FromSeconds(1));
            }
        }
    }

    /// <inheritdoc/>
    public override IMigrationProvider CreateMigrationProvider() => new PostgresMigrationProvider();

    /// <inheritdoc/>
    public override async Task<string> CreateDatabaseAsync(CancellationToken cancellationToken)
    {
        Assert.SkipWhen(_serverConnectionString is null, _unavailableReason);

        // The name is generated here, never taken from input; a database name cannot be a parameter.
        var name = $"stratos_test_{Guid.CreateVersion7():N}";
        await using var connection = new NpgsqlConnection(_serverConnectionString);
        await connection.OpenAsync(cancellationToken);
        await ExecuteAsync(connection, $"CREATE DATABASE {name}", cancellationToken);
        _databases.Add(name);

        // Each throwaway database has its own pool, and an idle pool keeps its connections for minutes. Across the many
        // test classes of one run they add up to the server's max_connections (53300). Without pooling, a connection is
        // closed when the test disposes it, so no idle connection outlives its database.
        return new NpgsqlConnectionStringBuilder(_serverConnectionString) { Database = name, Pooling = false }.ConnectionString;
    }

    /// <inheritdoc/>
    public override IServiceProvider CreateServices(string connectionString) =>
        new ServiceCollection()
            .AddSingleton(Options.Create(new DatabaseOptions { Provider = PostgresDatabase.ProviderName, ConnectionString = connectionString }))
            .AddStratosPostgres()
            .BuildServiceProvider();

    /// <inheritdoc/>
    public override async Task<DbConnection> OpenConnectionAsync(string connectionString, CancellationToken cancellationToken)
    {
        DapperConventions.Apply();
        PostgresTypeHandlers.Register();

        var connection = new NpgsqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        return connection;
    }

    /// <inheritdoc/>
    public override async Task<IReadOnlyList<string>> GetTableNamesAsync(DbConnection connection, CancellationToken cancellationToken) =>
    [
        .. await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT tablename::text FROM pg_tables WHERE schemaname = 'public'",
            cancellationToken: cancellationToken)),
    ];

    /// <inheritdoc/>
    public override async Task<IReadOnlyList<SchemaColumn>> GetColumnsAsync(DbConnection connection, CancellationToken cancellationToken)
    {
        const string Sql = """
            SELECT table_name::text AS table_name, column_name::text AS column_name, (is_nullable = 'YES') AS is_nullable
            FROM information_schema.columns
            WHERE table_schema = 'public'
            """;
        return [.. await connection.QueryAsync<SchemaColumn>(new CommandDefinition(Sql, cancellationToken: cancellationToken))];
    }

    /// <inheritdoc/>
    public override Task<ConstraintViolation?> ReadViolationAsync(DbException exception, DbConnection connection, CancellationToken cancellationToken)
    {
        ViolationKind? kind = (exception as PostgresException)?.SqlState switch
        {
            PostgresErrorCodes.UniqueViolation => ViolationKind.Unique,
            PostgresErrorCodes.ForeignKeyViolation => ViolationKind.ForeignKey,
            PostgresErrorCodes.CheckViolation => ViolationKind.Check,
            PostgresErrorCodes.NotNullViolation => ViolationKind.NotNull,
            _ => null,
        };
        return Task.FromResult(kind is null ? null : new ConstraintViolation(kind.Value, ((PostgresException)exception).ConstraintName));
    }

    private static async Task ExecuteAsync(NpgsqlConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = new NpgsqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static bool IsCi() =>
        string.Equals(Environment.GetEnvironmentVariable("CI"), "true", StringComparison.OrdinalIgnoreCase);
}
