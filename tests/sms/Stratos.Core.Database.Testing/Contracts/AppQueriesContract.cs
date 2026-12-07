// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Stratos.Core.Apps;
using Stratos.Core.Store;
using Stratos.Sdk.Apps;
using Stratos.Sdk.Store;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IAppQueries"/> and migration 0025 must have on every database provider (APPS-01): only the
/// official store exists at first, an account sees the apps open to everyone and those given to it, each with its store.
/// Each provider's test project derives one class. Apps are written with SQL here: installing them is ORB's work.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class AppQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that a new server has exactly one store, the official one with no URL, and lists no app; then that an
    /// account sees the apps open to every account and those given to it, never another account's, the official store's
    /// first, each with the store it came from. One test, because the class's database is shared by its tests.
    /// </summary>
    [Fact]
    public async Task ListForAccountAsync_NewServerThenSomeAppsGiven_ListsWhatTheAccountMayUse()
    {
        // Arrange
        var queries = await GetAsync<IAppQueries>();
        var marko = await SeedAccountAsync();
        var ida = await SeedAccountAsync();
        await using var connection = await OpenConnectionAsync();
        var stores = (await connection.QueryAsync<(Guid Id, string Name, string? Url)>(new CommandDefinition(
            "SELECT id, name, url FROM package_stores", cancellationToken: Cancel))).ToArray();
        var before = await queries.ListForAccountAsync(marko.Id, Cancel);
        var thirdParty = Guid.CreateVersion7();
        await InsertStoreAsync(connection, null, thirdParty, "Ana's store", "https://store.example.test/index.json", isOfficial: false);
        await InsertAppAsync(connection, null, PackageStores.OfficialId, "weather", "Weather", allAccounts: true);
        await InsertAppAsync(connection, null, thirdParty, "chess", "Chess", allAccounts: false, marko.Id);
        await InsertAppAsync(connection, null, thirdParty, "atlas", "Atlas", allAccounts: false, ida.Id);

        // Act
        var forMarko = await queries.ListForAccountAsync(marko.Id, Cancel);
        var forIda = await queries.ListForAccountAsync(ida.Id, Cancel);

        // Assert
        stores.Should().Equal((PackageStores.OfficialId, PackageStores.OfficialName, (string?)null));
        before.Should().BeEmpty();
        forMarko.Select(app => app.Id).Should().Equal("weather", "chess");
        forIda.Select(app => app.Id).Should().Equal("weather", "atlas");
        forMarko[0].Store.Should().Be(new PackageStoreDto(PackageStores.OfficialId, "Orbit", true));
        forMarko[1].Store.Should().Be(new PackageStoreDto(thirdParty, "Ana's store", false));
        forMarko[1].Tier.Should().Be(AppTier.Mini);
        forMarko[1].Clients.Should().Equal(AppClient.Smp, AppClient.SmpTvWeb);
    }

    /// <summary>
    /// Verifies the table rules: one app per identifier even from another store, one official store, the official store
    /// without a URL, and only known clients. Each scenario runs in a transaction that is rolled back.
    /// </summary>
    /// <param name="scenario">What is wrong.</param>
    [Theory]
    [InlineData("sameIdOtherStore")]
    [InlineData("secondOfficial")]
    [InlineData("officialWithUrl")]
    [InlineData("unknownClient")]
    public async Task Schema_InvalidRow_IsRefused(string scenario)
    {
        // Arrange
        await using var connection = await OpenConnectionAsync();
        await using var transaction = await connection.BeginTransactionAsync(Cancel);
        var store = Guid.CreateVersion7();
        await InsertStoreAsync(connection, transaction, store, "Other", $"https://{store:N}.example.test/index.json", isOfficial: false);
        await InsertAppAsync(connection, transaction, PackageStores.OfficialId, "clock", "Clock", allAccounts: true);

        // Act
        Func<Task> act = scenario switch
        {
            "sameIdOtherStore" => () => InsertAppAsync(connection, transaction, store, "clock", "Clock", allAccounts: true),
            "secondOfficial" => () => InsertStoreAsync(connection, transaction, Guid.CreateVersion7(), "Orbit 2", url: null, isOfficial: true),
            "officialWithUrl" => () => InsertStoreAsync(connection, transaction, Guid.CreateVersion7(), "Fake", "https://fake.example.test/", isOfficial: true),
            _ => () => InsertAppAsync(connection, transaction, store, "timer", "Timer", allAccounts: true, clients: "smp,tv"),
        };

        // Assert
        await act.Should().ThrowAsync<DbException>();
        await transaction.RollbackAsync(Cancel);
    }

    private static async Task InsertStoreAsync(DbConnection connection, DbTransaction? transaction, Guid id, string name, string? url, bool isOfficial) =>
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO package_stores (id, name, url, is_official, added_at, public_keys) VALUES (@id, @name, @url, @isOfficial, @now, @keys)",
            new { id, name, url, isOfficial, now = _now, keys = isOfficial ? null : "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA" },
            transaction,
            cancellationToken: Cancel));

    private static async Task InsertAppAsync(
        DbConnection connection, DbTransaction? transaction, Guid storeId, string appId, string name, bool allAccounts, Guid? accountId = null, string clients = "smp,smpTvWeb")
    {
        var id = Guid.CreateVersion7();
        await connection.ExecuteAsync(new CommandDefinition(
            """
            INSERT INTO installed_apps (id, store_id, app_id, name, version, tier, clients, all_accounts, installed_at, updated_at)
            VALUES (@id, @storeId, @appId, @name, '1.0.0', 'mini', @clients, @allAccounts, @now, @now)
            """,
            new { id, storeId, appId, name, clients, allAccounts, now = _now },
            transaction,
            cancellationToken: Cancel));
        if (accountId is { } account)
        {
            await connection.ExecuteAsync(new CommandDefinition(
                "INSERT INTO installed_app_accounts (installed_app_id, account_id) VALUES (@id, @account)",
                new { id, account },
                transaction,
                cancellationToken: Cancel));
        }
    }
}
