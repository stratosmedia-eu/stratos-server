// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using System.Globalization;
using Dapper;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// Checks migration 0032 (SEAMS-01) on every provider: it applies to a database that already holds rows, the new
/// columns read as NULL, the new tables start empty, and their rules hold under the same constraint names.
/// </summary>
/// <param name="database">The provider's assembly fixture.</param>
public abstract class SeamsSchemaContract(DatabaseFixture database)
{
    private const string SeamsMigration = "0032_add_seams.sql";

    private static readonly DateTimeOffset _now = new(2026, 10, 22, 18, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that 0032 applies to a database migrated up to 0031 that already holds progress, a device, a file and a
    /// collection, keeps those rows, and leaves every new column NULL.
    /// </summary>
    [Fact]
    public async Task Apply0032_DatabaseWithRows_KeepsRowsAndAddsNullColumns()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = await database.CreateDatabaseAsync(cancellationToken);
        await using var connection = await database.OpenConnectionAsync(connectionString, cancellationToken);
        foreach (var name in database.GetMigrationNames().Where(name => Number(name) < Number(SeamsMigration)))
        {
            await ExecuteAsync(connection, database.ReadMigration(name));
        }

        var rows = await InsertRowsAsync(connection);

        // Act
        await ExecuteAsync(connection, database.ReadMigration(SeamsMigration));

        // Assert
        var state = (await QueryAsync<NullCount>(
            connection,
            "SELECT count(*) AS total, count(hidden_at) + count(watchlist_at) + count(personal_rating) AS set_values FROM playback_states")).Single();
        state.Should().Be(new NullCount { Total = 1, SetValues = 0 });
        (await QueryAsync<NullCount>(connection, "SELECT count(*) AS total, count(leaving_at) AS set_values FROM media_items")).Single()
            .Should().Be(new NullCount { Total = 1, SetValues = 0 });
        (await QueryAsync<NullCount>(connection, "SELECT count(*) AS total, count(version_kind) + count(version_language) AS set_values FROM media_item_files")).Single()
            .Should().Be(new NullCount { Total = 1, SetValues = 0 });
        (await QueryAsync<NullCount>(connection, "SELECT count(*) AS total, count(default_profile_id) AS set_values FROM devices")).Single()
            .Should().Be(new NullCount { Total = 1, SetValues = 0 });
        (await QueryAsync<NullCount>(connection, "SELECT count(*) AS total, count(parent_collection_id) AS set_values FROM collections")).Single()
            .Should().Be(new NullCount { Total = 1, SetValues = 0 });
        (await QueryAsync<long>(connection, "SELECT count(*) FROM preferences")).Single().Should().Be(0);
        (await QueryAsync<long>(connection, "SELECT count(*) FROM second_factors")).Single().Should().Be(0);
        (await QueryAsync<Guid>(connection, "SELECT profile_id FROM playback_states")).Single().Should().Be(rows.ProfileId);
    }

    /// <summary>Verifies that deleting a profile clears it as a device's default profile and keeps the device.</summary>
    [Fact]
    public async Task Devices_DefaultProfileDeleted_IsCleared()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var rows = await InsertRowsAsync(connection);
        await ExecuteAsync(connection, "UPDATE devices SET default_profile_id = @ProfileId", new { rows.ProfileId });

        // Act
        await ExecuteAsync(connection, "DELETE FROM profiles WHERE id = @ProfileId", new { rows.ProfileId });

        // Assert
        (await QueryAsync<NullCount>(connection, "SELECT count(*) AS total, count(default_profile_id) AS set_values FROM devices")).Single()
            .Should().Be(new NullCount { Total = 1, SetValues = 0 });
    }

    /// <summary>Verifies that deleting a parent collection keeps the nested one, at the top level.</summary>
    [Fact]
    public async Task Collections_ParentDeleted_KeepsTheChild()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var parentId = await InsertCollectionAsync(connection, "Parent");
        var childId = await InsertCollectionAsync(connection, "Child");
        await ExecuteAsync(connection, "UPDATE collections SET parent_collection_id = @parentId WHERE id = @childId", new { parentId, childId });

        // Act
        await ExecuteAsync(connection, "DELETE FROM collections WHERE id = @parentId", new { parentId });

        // Assert
        (await QueryAsync<NullCount>(connection, "SELECT count(*) AS total, count(parent_collection_id) AS set_values FROM collections")).Single()
            .Should().Be(new NullCount { Total = 1, SetValues = 0 });
    }

    /// <summary>Verifies that a personal rating outside 0-100 is refused.</summary>
    [Fact]
    public async Task PlaybackStates_PersonalRatingAbove100_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        await InsertRowsAsync(connection);

        // Act
        var act = () => ExecuteAsync(connection, "UPDATE playback_states SET personal_rating = 101");

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "playback_states_personal_rating_range");
    }

    /// <summary>Verifies that a server-scope preference has no scope ID and an account-scope one needs it.</summary>
    /// <param name="scope">The preference scope.</param>
    /// <param name="withScopeId">Whether the row names a scope ID.</param>
    [Theory]
    [InlineData("server", true)]
    [InlineData("account", false)]
    public async Task Preferences_ScopeIdThatDoesNotFitTheScope_IsRejected(string scope, bool withScopeId)
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();

        // Act
        var act = () => InsertPreferenceAsync(connection, scope, withScopeId ? Guid.CreateVersion7() : null, "subtitles.language");

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "preferences_scope_id_for_scope");
    }

    /// <summary>Verifies that one key has one value per scope: twice on the server, or twice on one profile, is refused.</summary>
    /// <param name="scope">The preference scope.</param>
    /// <param name="constraint">The unique index that refuses the second row.</param>
    [Theory]
    [InlineData("server", "preferences_server_key")]
    [InlineData("profile", "preferences_scope_key")]
    public async Task Preferences_SameKeyTwiceInOneScope_IsRejected(string scope, string constraint)
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        Guid? scopeId = scope == "server" ? null : Guid.CreateVersion7();
        await InsertPreferenceAsync(connection, scope, scopeId, "audio.language");

        // Act
        var act = () => InsertPreferenceAsync(connection, scope, scopeId, "audio.language");

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Unique, constraint);
    }

    /// <summary>Verifies that deleting an account removes its second factors.</summary>
    [Fact]
    public async Task SecondFactors_AccountDeleted_AreRemoved()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var rows = await InsertRowsAsync(connection);
        await ExecuteAsync(
            connection,
            "INSERT INTO second_factors (id, account_id, kind, created_at) VALUES (@id, @AccountId, 'totp', @now)",
            new { id = Guid.CreateVersion7(), rows.AccountId, now = _now });

        // Act
        await ExecuteAsync(connection, "DELETE FROM accounts WHERE id = @AccountId", new { rows.AccountId });

        // Assert
        (await QueryAsync<long>(connection, "SELECT count(*) FROM second_factors")).Single().Should().Be(0);
    }

    private static int Number(string migrationName) => int.Parse(migrationName.AsSpan(0, 4), CultureInfo.InvariantCulture);

    private static Task<int> InsertPreferenceAsync(DbConnection connection, string scope, Guid? scopeId, string key) =>
        ExecuteAsync(
            connection,
            "INSERT INTO preferences (id, scope, scope_id, key, value, updated_at) VALUES (@id, @scope, @scopeId, @key, '\"hr\"', @now)",
            new { id = Guid.CreateVersion7(), scope, scopeId, key, now = _now });

    private static async Task<Guid> InsertCollectionAsync(DbConnection connection, string name)
    {
        var id = Guid.CreateVersion7();
        await ExecuteAsync(
            connection,
            """
            INSERT INTO collections (id, name, sort_name, item_order, date_created, date_modified)
            VALUES (@id, @name, @name, 'release', @now, @now)
            """,
            new { id, name, now = _now });
        return id;
    }

    /// <summary>
    /// Inserts, with the columns of the schema up to 0031 only: a library with a root and an item with a file, an account
    /// with a profile that has progress on the item, a device, and a server collection.
    /// </summary>
    private static async Task<SeamRows> InsertRowsAsync(DbConnection connection)
    {
        var rows = new SeamRows(Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7(), Guid.CreateVersion7());
        const string Sql = """
            INSERT INTO libraries (id, name, media_type, plugin_id, created_at, updated_at)
            VALUES (@LibraryId, 'Films', 'video', 'stratos.video', @now, @now);
            INSERT INTO library_roots (id, library_id, kind, location) VALUES (@RootId, @LibraryId, 'local', '/media/films');
            INSERT INTO media_items (id, library_id, kind, title, sort_title, year, root_id, path, duration_ms, external_ids, date_added, date_modified)
            VALUES (@ItemId, @LibraryId, 'movie', 'Film', 'film', 1999, @RootId, 'Film.mkv', 8160000, '{}', @now, @now);
            INSERT INTO media_item_files (media_item_id, size_bytes, modified_at, stage_attempts) VALUES (@ItemId, 1024, @now, 0);
            INSERT INTO accounts (id, email, password_hash, is_server_admin, max_concurrent_streams, is_household, rating_country, created_at, updated_at)
            VALUES (@AccountId, 'ana@example.com', 'hash', false, 2, false, 'HR', @now, @now);
            INSERT INTO profiles (id, account_id, household_profile_id, name, is_account_admin, is_kid, created_at, updated_at)
            VALUES (@ProfileId, @AccountId, @household, 'Ana', true, false, @now, @now);
            INSERT INTO playback_states (profile_id, media_item_id, position_ms, is_played, last_played_at)
            VALUES (@ProfileId, @ItemId, 90000, false, @now);
            INSERT INTO devices (account_id, device_id, name, client, client_version, created_at, last_seen_at)
            VALUES (@AccountId, @device, 'Phone', 'SMP', '1.0', @now, @now);
            """;
        await ExecuteAsync(connection, Sql, new
        {
            rows.LibraryId,
            rows.RootId,
            rows.ItemId,
            rows.AccountId,
            rows.ProfileId,
            household = Guid.CreateVersion7(),
            device = Guid.CreateVersion7(),
            now = _now,
        });
        await InsertCollectionAsync(connection, "Trilogy");
        return rows;
    }

    private async Task ShouldViolateAsync(DbConnection connection, Func<Task> act, ViolationKind kind, string constraint)
    {
        var exception = (await act.Should().ThrowAsync<DbException>()).Which;
        var violation = await database.ReadViolationAsync(exception, connection, TestContext.Current.CancellationToken);
        violation.Should().Be(new ConstraintViolation(kind, constraint));
    }

    private Task<DbConnection> OpenMigratedDatabaseAsync() =>
        database.OpenMigratedDatabaseAsync(TestContext.Current.CancellationToken);

    private static Task<int> ExecuteAsync(DbConnection connection, string sql, object? parameters = null) =>
        connection.ExecuteAsync(new CommandDefinition(sql, parameters, cancellationToken: TestContext.Current.CancellationToken));

    private static async Task<IReadOnlyList<T>> QueryAsync<T>(DbConnection connection, string sql, object? parameters = null) =>
        [.. await connection.QueryAsync<T>(new CommandDefinition(sql, parameters, cancellationToken: TestContext.Current.CancellationToken))];

    /// <summary>The IDs of the rows <see cref="InsertRowsAsync"/> writes.</summary>
    private sealed record SeamRows(Guid LibraryId, Guid RootId, Guid ItemId, Guid AccountId, Guid ProfileId);

    /// <summary>How many rows a table has and how many values the new columns hold.</summary>
    private sealed record NullCount
    {
        public long Total { get; set; }

        public long SetValues { get; set; }
    }
}
