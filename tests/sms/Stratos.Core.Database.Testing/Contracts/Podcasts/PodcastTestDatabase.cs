// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Database.Migrations;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Podcasts;
using Stratos.Plugin.Podcasts.Data;

namespace Stratos.Core.Database.Testing.Contracts.Podcasts;

/// <summary>
/// A migrated database with the podcasts plugin's tables too (POD-01), and the podcast store on it. Each provider's
/// test project derives a one-line class fixture from it.
/// </summary>
/// <param name="fixture">The provider's fixture.</param>
public abstract class PodcastTestDatabase(DatabaseFixture fixture) : TestDatabase(fixture)
{
    private IServiceProvider? _podcasts;

    /// <summary>Gets the podcast store on this database.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The store.</returns>
    public async Task<IPodcastStore> GetPodcastStoreAsync(CancellationToken cancellationToken)
    {
        var services = await GetServicesAsync(cancellationToken);
        _podcasts ??= new ServiceCollection()
            .AddSingleton(services.GetRequiredService<IDbConnectionFactory>())
            .AddSingleton(services.GetRequiredService<IOptions<DatabaseOptions>>())
            .AddPodcastData()
            .BuildServiceProvider();
        return _podcasts.GetRequiredService<IPodcastStore>();
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<MigrationSource> GetPluginSources(string providerName)
    {
        var assembly = typeof(PodcastsPlugin).Assembly;
        return [MigrationSource.ForPlugin(PodcastsPlugin.PluginId, assembly, PluginMigrations.GetResourcePrefix(assembly, providerName))];
    }
}
