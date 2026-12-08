// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Database.Migrations;
using Stratos.Core.Libraries.Queries;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Music;
using Stratos.Plugin.Music.Data;

namespace Stratos.Core.Database.Testing.Contracts.Music;

/// <summary>
/// A migrated database with the music plugin's tables too (MUS-01), and the music store on it. Each provider's test
/// project derives a one-line class fixture from it.
/// </summary>
/// <param name="fixture">The provider's fixture.</param>
public abstract class MusicTestDatabase(DatabaseFixture fixture) : TestDatabase(fixture)
{
    private IServiceProvider? _music;

    /// <summary>Gets the music store on this database.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The store.</returns>
    public Task<IMusicStore> GetMusicStoreAsync(CancellationToken cancellationToken) => GetMusicAsync<IMusicStore>(cancellationToken);

    /// <summary>Gets a service of the music plugin's data access on this database (store, playlist store, queries).</summary>
    /// <typeparam name="T">The service.</typeparam>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The service.</returns>
    public async Task<T> GetMusicAsync<T>(CancellationToken cancellationToken)
        where T : notnull
    {
        var services = await GetServicesAsync(cancellationToken);
        _music ??= new ServiceCollection()
            .AddSingleton(services.GetRequiredService<IDbConnectionFactory>())
            .AddSingleton(services.GetRequiredService<ILibraryQueries>())
            .AddSingleton(services.GetRequiredService<IOptions<DatabaseOptions>>())
            .AddMusicData()
            .BuildServiceProvider();
        return _music.GetRequiredService<T>();
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<MigrationSource> GetPluginSources(string providerName)
    {
        var assembly = typeof(MusicPlugin).Assembly;
        return [MigrationSource.ForPlugin(MusicPlugin.PluginId, assembly, PluginMigrations.GetResourcePrefix(assembly, providerName))];
    }
}
