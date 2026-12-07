// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Database.Migrations;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Comics;
using Stratos.Plugin.Comics.Data;

namespace Stratos.Core.Database.Testing.Contracts.Comics;

/// <summary>
/// A migrated database with the comics plugin's tables too (CMX-01), and the comic store on it. Each provider's
/// test project derives a one-line class fixture from it.
/// </summary>
/// <param name="fixture">The provider's fixture.</param>
public abstract class ComicTestDatabase(DatabaseFixture fixture) : TestDatabase(fixture)
{
    private IServiceProvider? _comics;

    /// <summary>Gets the comic store on this database.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The store.</returns>
    public async Task<IComicStore> GetComicStoreAsync(CancellationToken cancellationToken)
    {
        var services = await GetServicesAsync(cancellationToken);
        _comics ??= new ServiceCollection()
            .AddSingleton(services.GetRequiredService<IDbConnectionFactory>())
            .AddSingleton(services.GetRequiredService<IOptions<DatabaseOptions>>())
            .AddComicData()
            .BuildServiceProvider();
        return _comics.GetRequiredService<IComicStore>();
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<MigrationSource> GetPluginSources(string providerName)
    {
        var assembly = typeof(ComicsPlugin).Assembly;
        return [MigrationSource.ForPlugin(ComicsPlugin.PluginId, assembly, PluginMigrations.GetResourcePrefix(assembly, providerName))];
    }
}
