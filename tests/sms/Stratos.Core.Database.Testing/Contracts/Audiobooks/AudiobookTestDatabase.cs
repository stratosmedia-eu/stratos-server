// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Database.Migrations;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Audiobooks;
using Stratos.Plugin.Audiobooks.Data;

namespace Stratos.Core.Database.Testing.Contracts.Audiobooks;

/// <summary>
/// A migrated database with the audiobooks plugin's tables too (ABK-01), and the audiobook store on it. Each provider's
/// test project derives a one-line class fixture from it.
/// </summary>
/// <param name="fixture">The provider's fixture.</param>
public abstract class AudiobookTestDatabase(DatabaseFixture fixture) : TestDatabase(fixture)
{
    private IServiceProvider? _audiobooks;

    /// <summary>Gets the audiobook store on this database.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The store.</returns>
    public async Task<IAudiobookStore> GetAudiobookStoreAsync(CancellationToken cancellationToken)
    {
        var services = await GetServicesAsync(cancellationToken);
        _audiobooks ??= new ServiceCollection()
            .AddSingleton(services.GetRequiredService<IDbConnectionFactory>())
            .AddSingleton(services.GetRequiredService<IOptions<DatabaseOptions>>())
            .AddAudiobookData()
            .BuildServiceProvider();
        return _audiobooks.GetRequiredService<IAudiobookStore>();
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<MigrationSource> GetPluginSources(string providerName)
    {
        var assembly = typeof(AudiobooksPlugin).Assembly;
        return [MigrationSource.ForPlugin(AudiobooksPlugin.PluginId, assembly, PluginMigrations.GetResourcePrefix(assembly, providerName))];
    }
}
