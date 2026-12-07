// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;

namespace Stratos.Database.Sqlite.Tests;

/// <summary>Tests what the provider does to a database file before the first connection is handed out.</summary>
/// <param name="sqlite">The fixture shared by the test assembly.</param>
public sealed class SqliteDatabaseFileTests(SqliteFixture sqlite)
{
    /// <summary>Verifies that a new file is switched to the write-ahead log and stamped with the collation version.</summary>
    [Fact]
    public void Prepare_NewFile_UsesTheWriteAheadLogAndStampsTheCollationVersion()
    {
        // Arrange
        var connectionString = sqlite.CreateDatabase();

        // Act
        SqliteDatabaseFile.Prepare(connectionString);

        // Assert
        using var connection = SqliteConnections.Open(connectionString);
        connection.ExecuteScalar<string>("PRAGMA journal_mode").Should().Be("wal");
        connection.ExecuteScalar<int>("PRAGMA user_version").Should().Be(SqliteText.CollationVersion);
    }

    /// <summary>Verifies that the second start of a server finds nothing to rebuild.</summary>
    [Fact]
    public void Prepare_SameCollationVersion_RebuildsNothing()
    {
        // Arrange
        var connectionString = sqlite.CreateDatabase();
        SqliteDatabaseFile.Prepare(connectionString);

        // Act
        var rebuilt = SqliteDatabaseFile.Prepare(connectionString);

        // Assert
        rebuilt.Should().BeFalse();
    }

    /// <summary>
    /// Verifies that indexes built with other collation data are rebuilt: an index left in the old order
    /// would return rows in the wrong order, or miss them.
    /// </summary>
    [Fact]
    public async Task Prepare_OtherCollationVersion_RebuildsTheIndexes()
    {
        // Arrange: an index built while "stratos_unicode" meant byte order, as if the collation data had changed.
        var cancellationToken = TestContext.Current.CancellationToken;
        var connectionString = sqlite.CreateDatabase();
        SqliteDatabaseFile.Prepare(connectionString);
        await using (var stale = new Microsoft.Data.Sqlite.SqliteConnection(connectionString))
        {
            await stale.OpenAsync(cancellationToken);
            stale.CreateCollation(SqliteText.Collation, string.CompareOrdinal);
            await stale.ExecuteAsync(new CommandDefinition(
                $"""
                CREATE TABLE titles (title TEXT NOT NULL COLLATE {SqliteText.Collation});
                CREATE INDEX titles_title_idx ON titles (title);
                INSERT INTO titles (title) VALUES ('Zorro'), ('Čarobnjak'), ('Dune');
                PRAGMA user_version = {SqliteText.CollationVersion + 1};
                """,
                cancellationToken: cancellationToken));
        }

        // Act
        var rebuilt = SqliteDatabaseFile.Prepare(connectionString);

        // Assert
        rebuilt.Should().BeTrue();
        await using var connection = await SqliteConnections.OpenAsync(connectionString, cancellationToken);
        (await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT title FROM titles INDEXED BY titles_title_idx ORDER BY title", cancellationToken: cancellationToken)))
            .Should().Equal("Čarobnjak", "Dune", "Zorro");
        (await connection.ExecuteScalarAsync<int>(new CommandDefinition("PRAGMA user_version", cancellationToken: cancellationToken)))
            .Should().Be(SqliteText.CollationVersion);
    }

    /// <summary>Verifies which connection strings name a file whose folder the provider creates.</summary>
    /// <param name="connectionString">The connection string.</param>
    /// <param name="isFile">Whether it names a file on disk.</param>
    [Theory]
    [InlineData("Data Source=/var/lib/stratos/database/stratos.db", true)]
    [InlineData("Data Source=stratos.db", true)]
    [InlineData("Data Source=:memory:", false)]
    [InlineData("Data Source=shared;Mode=Memory;Cache=Shared", false)]
    [InlineData("Data Source=file:stratos.db?mode=ro", false)]
    public void GetFilePath_ConnectionString_FindsTheFile(string connectionString, bool isFile)
    {
        // Act
        var path = SqliteConnections.GetFilePath(connectionString);

        // Assert
        (path is not null).Should().Be(isFile);
        if (path is not null)
        {
            Path.IsPathFullyQualified(path).Should().BeTrue();
        }
    }
}
