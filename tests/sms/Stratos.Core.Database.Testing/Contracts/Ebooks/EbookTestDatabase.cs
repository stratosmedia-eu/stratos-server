// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Stratos.Core.Database.Migrations;
using Stratos.Plugin.Abstractions.Migrations;
using Stratos.Plugin.Ebooks;
using Stratos.Plugin.Ebooks.Data;

namespace Stratos.Core.Database.Testing.Contracts.Ebooks;

/// <summary>
/// A migrated database with the ebooks plugin's tables too (EBK-01), and the ebook store on it. Each provider's
/// test project derives a one-line class fixture from it.
/// </summary>
/// <param name="fixture">The provider's fixture.</param>
public abstract class EbookTestDatabase(DatabaseFixture fixture) : TestDatabase(fixture)
{
    private IServiceProvider? _ebooks;

    /// <summary>Gets the ebook store on this database.</summary>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The store.</returns>
    public async Task<IEbookStore> GetEbookStoreAsync(CancellationToken cancellationToken)
    {
        var services = await GetServicesAsync(cancellationToken);
        _ebooks ??= new ServiceCollection()
            .AddSingleton(services.GetRequiredService<IDbConnectionFactory>())
            .AddSingleton(services.GetRequiredService<IOptions<DatabaseOptions>>())
            .AddEbookData()
            .BuildServiceProvider();
        return _ebooks.GetRequiredService<IEbookStore>();
    }

    /// <inheritdoc/>
    protected override IReadOnlyList<MigrationSource> GetPluginSources(string providerName)
    {
        var assembly = typeof(EbooksPlugin).Assembly;
        return [MigrationSource.ForPlugin(EbooksPlugin.PluginId, assembly, PluginMigrations.GetResourcePrefix(assembly, providerName))];
    }
}
