// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;

namespace Stratos.Core.Database.Testing;

/// <summary>
/// A class fixture: one migrated database for all tests of one test class, created on first use.
/// Test classes run in parallel, so no two of them see each other's data.
/// </summary>
/// <remarks>
/// <para>
/// The database is created lazily, inside a test, so that a machine without the provider's database skips
/// the test with <see cref="DatabaseFixture.CreateDatabaseAsync"/>'s message instead of failing the fixture.
/// </para>
/// <para>
/// xUnit injects fixtures by their exact type, so each provider's test project derives a class that takes
/// its own assembly fixture.
/// </para>
/// </remarks>
/// <param name="fixture">The provider's assembly fixture.</param>
public abstract class TestDatabase(DatabaseFixture fixture) : IAsyncDisposable
{
    private readonly Lock _gate = new();
    private Task<string>? _connectionString;
    private IServiceProvider? _services;

    /// <summary>Gets the provider's assembly fixture.</summary>
    public DatabaseFixture Fixture => fixture;

    /// <summary>Gets the connection string of this class's database, creating and migrating it on first use.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The connection string.</returns>
    public Task<string> GetConnectionStringAsync(CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            return _connectionString ??= CreateAsync(cancellationToken);
        }
    }

    /// <summary>Opens a connection to this class's database.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The open connection.</returns>
    public async Task<DbConnection> OpenConnectionAsync(CancellationToken cancellationToken) =>
        await fixture.OpenConnectionAsync(await GetConnectionStringAsync(cancellationToken), cancellationToken);

    /// <summary>
    /// Gets the services the server registers for the provider, over this class's database: the repositories
    /// and query services the contract suites test.
    /// </summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The service provider.</returns>
    public async Task<IServiceProvider> GetServicesAsync(CancellationToken cancellationToken)
    {
        var connectionString = await GetConnectionStringAsync(cancellationToken);
        lock (_gate)
        {
            return _services ??= fixture.CreateServices(connectionString);
        }
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        GC.SuppressFinalize(this);
        switch (_services)
        {
            case IAsyncDisposable asyncDisposable:
                await asyncDisposable.DisposeAsync();
                break;
            case IDisposable disposable:
                disposable.Dispose();
                break;
        }
    }

    /// <summary>
    /// Gets the plugin migrations to apply after the server's own, for a database that holds a plugin's tables too.
    /// </summary>
    /// <param name="providerName">The provider's name (<c>postgres</c>, <c>sqlite</c>), which picks the plugin's script folder.</param>
    /// <returns>The plugin sources; none by default.</returns>
    protected virtual IReadOnlyList<Migrations.MigrationSource> GetPluginSources(string providerName) => [];

    private async Task<string> CreateAsync(CancellationToken cancellationToken)
    {
        var connectionString = await fixture.CreateDatabaseAsync(cancellationToken);
        await fixture.CreateRunner(connectionString, [.. GetPluginSources(fixture.CreateMigrationProvider().Name)]).MigrateAsync(cancellationToken);
        return connectionString;
    }
}
