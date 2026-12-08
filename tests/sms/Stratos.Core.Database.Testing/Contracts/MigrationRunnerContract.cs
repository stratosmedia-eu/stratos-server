// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Stratos.Core.Database.Migrations;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// Tests the DbUp migration runner (DB-02) against a provider's real database: journaling, idempotence,
/// rollback of a failing script, and the separate journal of a plugin.
/// </summary>
/// <param name="database">The provider's assembly fixture.</param>
public abstract class MigrationRunnerContract(DatabaseFixture database)
{
    /// <summary>Verifies that a fresh database gets every embedded script, in order, and a journal row for each.</summary>
    [Fact]
    public async Task MigrateAsync_FreshDatabase_AppliesTheCoreScriptsInOrder()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await database.CreateDatabaseAsync(cancellationToken);

        // Act
        var applied = await database.CreateRunner(connectionString).MigrateAsync(cancellationToken);

        // Assert
        applied.Select(name => name[(name.LastIndexOf(".migrations.", StringComparison.Ordinal) + ".migrations.".Length)..])
            .Should().Equal(database.GetMigrationNames());
        await using var connection = await database.OpenConnectionAsync(connectionString, cancellationToken);
        (await QueryAsync(connection, "SELECT scriptname FROM schema_versions"))
            .Should().HaveCount(applied.Count);
    }

    /// <summary>Verifies that a second run changes nothing and reports no script.</summary>
    [Fact]
    public async Task MigrateAsync_RunTwice_SecondRunAppliesNothing()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await database.CreateDatabaseAsync(cancellationToken);
        var runner = database.CreateRunner(connectionString, DatabaseFixture.CreateTestPluginSource("widgets", "ok"));
        await runner.MigrateAsync(cancellationToken);

        // Act
        var second = await runner.MigrateAsync(cancellationToken);

        // Assert
        second.Should().BeEmpty();
    }

    /// <summary>Verifies that a plugin's scripts run after the core's and are journaled in the plugin's own table.</summary>
    [Fact]
    public async Task MigrateAsync_PluginSource_UsesItsOwnJournalTable()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await database.CreateDatabaseAsync(cancellationToken);

        // Act
        await database.CreateRunner(connectionString, DatabaseFixture.CreateTestPluginSource("widgets", "ok")).MigrateAsync(cancellationToken);

        // Assert
        await using var connection = await database.OpenConnectionAsync(connectionString, cancellationToken);
        var pluginJournal = await QueryAsync(connection, "SELECT scriptname FROM plugin_widgets_schema_versions");
        pluginJournal.Should().HaveCount(2).And.OnlyContain(name => name.Contains(".TestMigrations.ok.", StringComparison.Ordinal));
        var coreJournal = await QueryAsync(connection, "SELECT scriptname FROM schema_versions");
        coreJournal.Should().NotContain(name => name.Contains("TestMigrations", StringComparison.Ordinal));
        (await database.GetColumnsAsync(connection, cancellationToken))
            .Where(column => column.TableName == "widgets").Select(column => column.ColumnName)
            .Should().Contain("color");
    }

    /// <summary>
    /// Verifies that a failing script is reported with its name, that everything it did is rolled back, that the
    /// scripts before it stay applied, and that it is not journaled.
    /// </summary>
    [Fact]
    public async Task MigrateAsync_FailingScript_RollsBackThatScriptAndThrows()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await database.CreateDatabaseAsync(cancellationToken);
        var runner = database.CreateRunner(connectionString, DatabaseFixture.CreateTestPluginSource("gadgets", "failing"));

        // Act
        var act = () => runner.MigrateAsync(cancellationToken);

        // Assert
        var failure = (await act.Should().ThrowAsync<MigrationFailedException>()).Which;
        failure.SourceName.Should().Be("gadgets");
        failure.Script.Should().EndWith("0002_breaks_halfway.sql");
        await using var connection = await database.OpenConnectionAsync(connectionString, cancellationToken);
        (await database.GetTableNamesAsync(connection, cancellationToken)).Should().Contain("gadgets").And.NotContain("gizmos");
        (await QueryAsync(connection, "SELECT scriptname FROM plugin_gadgets_schema_versions"))
            .Should().ContainSingle().Which.Should().EndWith("0001_create_gadgets.sql");
    }

    /// <summary>Verifies that the favourites migration preserves both profiles, merges duplicates and drops the old store.</summary>
    [Fact]
    public async Task WatchlistMigration_ExistingFavorites_CombinesMarksWithoutReplacingNativeDates()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await database.CreateDatabaseAsync(cancellationToken);
        await using var connection = await database.OpenConnectionAsync(connectionString, cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            """
            CREATE TABLE profile_watchlist (
                profile_id integer, item_id integer, added_at text, PRIMARY KEY (profile_id, item_id)
            );
            CREATE TABLE profile_favorites (
                profile_id integer, media_item_id integer, created_at text, PRIMARY KEY (profile_id, media_item_id)
            );
            INSERT INTO profile_watchlist VALUES (1, 10, 'native'), (1, 12, 'native-only');
            INSERT INTO profile_favorites VALUES (1, 10, 'duplicate'), (1, 11, 'legacy'), (2, 10, 'other');
            """, cancellationToken: cancellationToken));
        var provider = database.CreateMigrationProvider();
        var core = provider.Core;
        var scriptName = core.ResourcePrefix + "0062_merge_favorites_into_watchlist.sql";

        // Act
        var result = provider.CreateEngineBuilder(connectionString, core.JournalTable)
            .WithScriptsEmbeddedInAssembly(core.Assembly, name => name == scriptName)
            .WithTransactionPerScript()
            .Build()
            .PerformUpgrade();

        // Assert
        result.Successful.Should().BeTrue(result.Error?.Message ?? string.Empty);
        result.Scripts.Select(script => script.Name).Should().Equal(scriptName);
        (await QueryAsync(connection, "SELECT added_at FROM profile_watchlist ORDER BY profile_id, item_id"))
            .Should().Equal("native", "legacy", "native-only", "other");
        (await database.GetTableNamesAsync(connection, cancellationToken)).Should().NotContain("profile_favorites");
    }

    private static async Task<IReadOnlyList<string>> QueryAsync(DbConnection connection, string sql) =>
        [.. await connection.QueryAsync<string>(new CommandDefinition(sql, cancellationToken: TestContext.Current.CancellationToken))];
}
