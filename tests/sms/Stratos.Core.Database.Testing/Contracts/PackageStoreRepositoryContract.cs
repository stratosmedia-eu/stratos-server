// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Cryptography;
using Dapper;
using Stratos.Core.Store;
using Stratos.Sdk.Store;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IPackageStoreRepository"/> and <see cref="IInstalledPackageQueries"/> must have on every
/// provider (ORB-03): no third-party store on a new server, round trips with the trusted keys, one store per URL, the
/// official store untouchable, and no removal while something installed from the store is still installed.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class PackageStoreRepositoryContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies the life of a third-party store: none at first; added, it comes back with its keys; the same URL again is
    /// refused; while an app from it is installed it cannot be removed and the app lists it as its store; then it can.
    /// One test, because the class's database is shared by its tests.
    /// </summary>
    [Fact]
    public async Task ThirdPartyStore_FromAddToRemove_KeepsTheRules()
    {
        // Arrange
        var stores = await GetAsync<IPackageStoreRepository>();
        var installed = await GetAsync<IInstalledPackageQueries>();
        var before = await stores.ListThirdPartyAsync(Cancel);
        var store = new ThirdPartyStore(
            Guid.CreateVersion7(), "Ana's store", new Uri("https://store.example.test/catalog.json"), _now,
            [new CatalogKey(RandomNumberGenerator.GetBytes(32)), new CatalogKey(RandomNumberGenerator.GetBytes(32))]);

        // Act
        var added = await stores.AddThirdPartyAsync(store, Cancel);
        var again = await stores.AddThirdPartyAsync(store with { Id = Guid.CreateVersion7(), Name = "Copy" }, Cancel);
        var listed = await stores.ListThirdPartyAsync(Cancel);
        var got = await stores.GetThirdPartyAsync(store.Id, Cancel);
        var official = await stores.GetThirdPartyAsync(PackageStores.OfficialId, Cancel);
        await InstallAppAsync(store.Id);
        var apps = await installed.ListAsync(Cancel);
        var inUse = await stores.RemoveThirdPartyAsync(store.Id, Cancel);
        await RemoveAppsAsync();
        var removed = await stores.RemoveThirdPartyAsync(store.Id, Cancel);
        var removedOfficial = await stores.RemoveThirdPartyAsync(PackageStores.OfficialId, Cancel);

        // Assert
        before.Should().BeEmpty("no third-party store is ever preconfigured");
        added.IsSuccess.Should().BeTrue();
        again.Error.Should().Be(StoreErrors.UrlTaken);
        listed.Should().ContainSingle();
        got.Should().NotBeNull();
        got!.Url.Should().Be(store.Url);
        got.Keys.Select(key => key.KeyId).Should().Equal(store.Keys.Select(key => key.KeyId));
        official.Should().BeNull("the official store is not a third-party store");
        apps.Should().ContainSingle().Which.Should().Be(new InstalledPackage(PackageKind.App, "chess", "1.0.0", store.Id));
        inUse.Error.Should().Be(StoreErrors.StoreInUse);
        removed.IsSuccess.Should().BeTrue();
        removedOfficial.Error.Should().Be(StoreErrors.StoreNotFound);
        (await stores.ListThirdPartyAsync(Cancel)).Should().BeEmpty();
    }

    private async Task InstallAppAsync(Guid storeId)
    {
        await using var connection = await OpenConnectionAsync();
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO installed_apps (id, store_id, app_id, name, version, tier, clients, all_accounts, installed_at, updated_at)
            VALUES (@id, @storeId, 'chess', 'Chess', '1.0.0', 'mini', 'smp', @all, @now, @now)
            """,
            new { id = Guid.CreateVersion7(), storeId, all = true, now = _now },
            cancellationToken: Cancel));
    }

    private async Task RemoveAppsAsync()
    {
        await using var connection = await OpenConnectionAsync();
        await connection.ExecuteAsync(new CommandDefinition("DELETE FROM installed_apps", cancellationToken: Cancel));
    }
}
