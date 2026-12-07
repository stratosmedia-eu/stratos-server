// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Database.Migrations;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Photos;
using Stratos.Plugin.Photos.Data;

namespace Stratos.Core.Database.Testing.Contracts.Photos;

/// <summary>
/// A migrated database with the photos plugin's tables too (PHOTO-01), and the photo store and queries on it. Each provider's
/// test project derives a one-line class fixture from it.
/// </summary>
/// <param name="fixture">The provider's fixture.</param>
public abstract class PhotoTestDatabase(DatabaseFixture fixture) : TestDatabase(fixture)
{
    private IServiceProvider? _photos;

    /// <summary>Gets a service of the photos plugin's data access on this database (store, queries).</summary>
    /// <typeparam name="T">The service.</typeparam>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The service.</returns>
    public async Task<T> GetPhotoAsync<T>(CancellationToken cancellationToken)
        where T : notnull
    {
        var services = await GetServicesAsync(cancellationToken);
        _photos ??= new ServiceCollection()
            .AddSingleton(services.GetRequiredService<IDbConnectionFactory>())
            .AddSingleton(services.GetRequiredService<IOptions<DatabaseOptions>>())
            .AddPhotoData()
            .BuildServiceProvider();
        return _photos.GetRequiredService<T>();
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<MigrationSource> GetPluginSources(string providerName)
    {
        var assembly = typeof(PhotosPlugin).Assembly;
        return [MigrationSource.ForPlugin(PhotosPlugin.PluginId, assembly, PluginMigrations.GetResourcePrefix(assembly, providerName))];
    }
}
