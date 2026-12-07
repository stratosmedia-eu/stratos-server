// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Microsoft.Data.Sqlite;

namespace Stratos.Database.Sqlite.Tests;

/// <summary>
/// Tests how the provider reads a broken schema rule from SQLite's error, for the cases the schema contract
/// does not reach. The repositories map these to domain errors (DB-05).
/// </summary>
/// <param name="sqlite">The fixture shared by the test assembly.</param>
public sealed class SqliteViolationTests(SqliteFixture sqlite)
{
    private const string InsertLibrary = """
        INSERT INTO libraries (id, name, media_type, plugin_id, created_at, updated_at)
        VALUES (@id, @name, 'video', 'video', '2026-10-11T12:00:00.000000Z', '2026-10-11T12:00:00.000000Z')
        """;

    /// <summary>Verifies that a duplicate primary key is reported under the name PostgreSQL gives it.</summary>
    [Fact]
    public async Task ReadAsync_DuplicatePrimaryKey_NamesItLikePostgres()
    {
        // Arrange
        await using var connection = await sqlite.OpenMigratedDatabaseAsync(TestContext.Current.CancellationToken);
        var id = Guid.CreateVersion7();
        await connection.ExecuteAsync(InsertLibrary, new { id, name = "Movies" });

        // Act
        var violation = await ReadAsync(connection, InsertLibrary, new { id, name = "Shows" });

        // Assert
        violation.Should().Be(new SqliteViolation(SqliteViolationKind.Unique, "libraries_pkey"));
    }

    /// <summary>Verifies that a duplicate composite primary key is found by its columns.</summary>
    [Fact]
    public async Task ReadAsync_DuplicateCompositePrimaryKey_NamesItLikePostgres()
    {
        // Arrange
        await using var connection = await sqlite.OpenMigratedDatabaseAsync(TestContext.Current.CancellationToken);
        var libraryId = Guid.CreateVersion7();
        var itemId = Guid.CreateVersion7();
        await connection.ExecuteAsync(InsertLibrary, new { id = libraryId, name = "Movies" });
        await connection.ExecuteAsync(
            """
            INSERT INTO media_items (id, library_id, kind, title, sort_title, external_ids, date_added, date_modified)
            VALUES (@itemId, @libraryId, 'movie', 'Item', 'item', '{}', '2026-10-11T12:00:00.000000Z', '2026-10-11T12:00:00.000000Z')
            """,
            new { itemId, libraryId });
        const string InsertRating = "INSERT INTO media_item_ratings (media_item_id, country, certification) VALUES (@itemId, 'HR', '12')";
        await connection.ExecuteAsync(InsertRating, new { itemId });

        // Act
        var violation = await ReadAsync(connection, InsertRating, new { itemId });

        // Assert
        violation.Should().Be(new SqliteViolation(SqliteViolationKind.Unique, "media_item_ratings_pkey"));
    }

    /// <summary>Verifies that a missing required value is reported as such; SQLite names the column, not a constraint.</summary>
    [Fact]
    public async Task ReadAsync_NullInRequiredColumn_ReportsNotNull()
    {
        // Arrange
        await using var connection = await sqlite.OpenMigratedDatabaseAsync(TestContext.Current.CancellationToken);

        // Act
        var violation = await ReadAsync(connection, InsertLibrary, new { id = Guid.CreateVersion7(), name = (string?)null });

        // Assert
        violation.Should().Be(new SqliteViolation(SqliteViolationKind.NotNull, null));
    }

    /// <summary>
    /// Verifies that a STRICT table refuses a value of the wrong type, and that this is left to the caller:
    /// it is a bug in a statement, not a rule a user can break.
    /// </summary>
    [Fact]
    public async Task ReadAsync_WrongTypeInStrictTable_ReturnsNull()
    {
        // Arrange
        await using var connection = await sqlite.OpenMigratedDatabaseAsync(TestContext.Current.CancellationToken);
        const string Sql = """
            INSERT INTO accounts (id, email, password_hash, is_server_admin, max_concurrent_streams, is_household, created_at, updated_at)
            VALUES ('id', 'ana@example.com', 'hash', 0, 'two', 0, '2026-10-11T12:00:00.000000Z', '2026-10-11T12:00:00.000000Z')
            """;

        // Act
        var act = () => connection.ExecuteAsync(Sql);

        // Assert
        var exception = (await act.Should().ThrowAsync<SqliteException>()).Which;
        exception.Message.Should().Contain("cannot store TEXT value in INTEGER column");
        (await SqliteViolation.ReadAsync(exception, connection, TestContext.Current.CancellationToken)).Should().BeNull();
    }

    /// <summary>Verifies that an error that is not about a constraint is left to the caller.</summary>
    [Fact]
    public async Task ReadAsync_OtherError_ReturnsNull()
    {
        // Arrange
        await using var connection = await sqlite.OpenMigratedDatabaseAsync(TestContext.Current.CancellationToken);

        // Act
        var act = () => connection.ExecuteAsync("SELECT nothing FROM nowhere");

        // Assert
        var exception = (await act.Should().ThrowAsync<SqliteException>()).Which;
        (await SqliteViolation.ReadAsync(exception, connection, TestContext.Current.CancellationToken)).Should().BeNull();
    }

    private static async Task<SqliteViolation?> ReadAsync(System.Data.Common.DbConnection connection, string sql, object parameters)
    {
        var act = () => connection.ExecuteAsync(sql, parameters);
        var exception = (await act.Should().ThrowAsync<SqliteException>()).Which;
        return await SqliteViolation.ReadAsync(exception, connection, TestContext.Current.CancellationToken);
    }
}
