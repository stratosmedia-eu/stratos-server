// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using Stratos.Core.Database.Migrations;

namespace Stratos.Core.Database.Testing;

/// <summary>
/// What one database provider gives the contract suites: empty databases, connections set up the way the
/// provider sets them up, and its catalog and errors in neutral terms. Each provider's test project has one
/// as its xUnit assembly fixture (DECISIONS.md D-15).
/// </summary>
public abstract class DatabaseFixture
{
    /// <summary>
    /// Gets a value indicating whether the database says which foreign key a statement broke. SQLite does not.
    /// </summary>
    public abstract bool NamesForeignKeys { get; }

    /// <summary>Creates the provider's migration provider, the one the server registers.</summary>
    /// <returns>The migration provider.</returns>
    public abstract IMigrationProvider CreateMigrationProvider();

    /// <summary>Creates a new, empty database. Skips the calling test when the provider's database is not available.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The connection string of the new database.</returns>
    public abstract Task<string> CreateDatabaseAsync(CancellationToken cancellationToken);

    /// <summary>Opens a connection the way the provider's connection factory does, with Dapper set up for the provider.</summary>
    /// <param name="connectionString">The connection string of the database.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The open connection.</returns>
    public abstract Task<DbConnection> OpenConnectionAsync(string connectionString, CancellationToken cancellationToken);

    /// <summary>
    /// Builds the services the server registers for this provider (connection factory, repositories, query
    /// services) over one test database, so the contract suites test what the host would resolve.
    /// </summary>
    /// <param name="connectionString">The connection string of the database.</param>
    /// <returns>The service provider. A provider that is disposable is disposed with the test class.</returns>
    public abstract IServiceProvider CreateServices(string connectionString);

    /// <summary>Lists the tables of the database, without the database's own.</summary>
    /// <param name="connection">An open connection.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The table names.</returns>
    public abstract Task<IReadOnlyList<string>> GetTableNamesAsync(DbConnection connection, CancellationToken cancellationToken);

    /// <summary>Lists the columns of every table of the database.</summary>
    /// <param name="connection">An open connection.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The columns.</returns>
    public abstract Task<IReadOnlyList<SchemaColumn>> GetColumnsAsync(DbConnection connection, CancellationToken cancellationToken);

    /// <summary>Reads which schema rule a failed statement broke.</summary>
    /// <param name="exception">The error the statement failed with.</param>
    /// <param name="connection">The connection the statement ran on.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The broken rule, or <c>null</c> when the error is not a constraint violation.</returns>
    public abstract Task<ConstraintViolation?> ReadViolationAsync(DbException exception, DbConnection connection, CancellationToken cancellationToken);

    /// <summary>Gets the file names of the provider's embedded migration scripts, in the order they run.</summary>
    /// <returns>The names, for example <c>0001_create_libraries.sql</c>.</returns>
    public IReadOnlyList<string> GetMigrationNames()
    {
        var source = CreateMigrationProvider().Core;
        return source.Assembly.GetManifestResourceNames()
            .Where(name => name.StartsWith(source.ResourcePrefix, StringComparison.Ordinal))
            .Select(name => name[source.ResourcePrefix.Length..])
            .Order(StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Reads one embedded migration script of the provider.</summary>
    /// <param name="name">The file name of the script.</param>
    /// <returns>The SQL text.</returns>
    /// <exception cref="InvalidOperationException">Thrown when the provider embeds no script of that name.</exception>
    public string ReadMigration(string name)
    {
        var source = CreateMigrationProvider().Core;
        using var stream = source.Assembly.GetManifestResourceStream(source.ResourcePrefix + name)
            ?? throw new InvalidOperationException($"Migration '{name}' is not embedded in the provider.");
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd();
    }

    /// <summary>Creates the real migration runner for a test database.</summary>
    /// <param name="connectionString">The connection string of the database to migrate.</param>
    /// <param name="pluginSources">Plugin migration sources to run after the server's own.</param>
    /// <returns>The runner.</returns>
    public MigrationRunner CreateRunner(string connectionString, params MigrationSource[] pluginSources)
    {
        var provider = CreateMigrationProvider();
        return new(
            provider,
            pluginSources,
            Options.Create(new DatabaseOptions { Provider = provider.Name, ConnectionString = connectionString }),
            NullLogger<MigrationRunner>.Instance);
    }

    /// <summary>Creates one of the test plugin sources embedded in this assembly (<c>TestMigrations/</c>).</summary>
    /// <param name="pluginId">The plugin identifier.</param>
    /// <param name="folder">The folder below <c>TestMigrations</c> that holds the scripts.</param>
    /// <returns>The source.</returns>
    public static MigrationSource CreateTestPluginSource(string pluginId, string folder)
    {
        var assembly = Assembly.GetExecutingAssembly();
        return MigrationSource.ForPlugin(pluginId, assembly, $"{assembly.GetName().Name}.TestMigrations.{folder}.");
    }

    /// <summary>Creates a database, applies the server's migrations with the real runner, and opens a connection to it.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The open connection.</returns>
    public async Task<DbConnection> OpenMigratedDatabaseAsync(CancellationToken cancellationToken)
    {
        var connectionString = await CreateDatabaseAsync(cancellationToken);
        await CreateRunner(connectionString).MigrateAsync(cancellationToken);
        return await OpenConnectionAsync(connectionString, cancellationToken);
    }
}
