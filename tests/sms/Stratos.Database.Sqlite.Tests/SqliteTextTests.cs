// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;

namespace Stratos.Database.Sqlite.Tests;

/// <summary>
/// Tests the text rules the provider adds to SQLite (DB-06.6): titles sort in linguistic order, and names
/// are compared without their casing, for every letter and not only ASCII ones.
/// </summary>
/// <param name="sqlite">The fixture shared by the test assembly.</param>
public sealed class SqliteTextTests(SqliteFixture sqlite)
{
    private static readonly DateTimeOffset _now = new(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);

    /// <summary>
    /// Verifies that the Croatian letters sort with their base letter and before the next one. Byte order,
    /// which is what SQLite does by itself, puts all of them after "z".
    /// </summary>
    /// <param name="first">The text that sorts first.</param>
    /// <param name="second">The text that sorts second.</param>
    [Theory]
    [InlineData("car", "čar")]
    [InlineData("car", "ćar")]
    [InlineData("čar", "dar")]
    [InlineData("ćar", "dar")]
    [InlineData("dar", "đar")]
    [InlineData("đar", "ear")]
    [InlineData("sar", "šar")]
    [InlineData("šar", "tar")]
    [InlineData("zar", "žar")]
    [InlineData("Čar", "dar")]
    [InlineData("Žar", "žarulja")]
    public void Compare_CroatianLetters_SortNextToTheirBaseLetter(string first, string second)
    {
        // Act
        var forward = SqliteText.Compare(first, second);
        var backward = SqliteText.Compare(second, first);

        // Assert
        forward.Should().BeNegative();
        backward.Should().BePositive();
    }

    /// <summary>Verifies that only identical texts compare as equal, so the order of an index is total.</summary>
    [Fact]
    public void Compare_TextsThatOrderTheSame_AreToldApartByCodePoint()
    {
        // Arrange: "é" as one code point and as "e" with a combining accent, which linguistic order treats as equal.
        const string Composed = "café";
        const string Decomposed = "café";

        // Act
        var different = SqliteText.Compare(Composed, Decomposed);
        var same = SqliteText.Compare(Composed, Composed);

        // Assert
        different.Should().NotBe(0);
        same.Should().Be(0);
    }

    /// <summary>
    /// Verifies that <c>ORDER BY sort_title</c> uses the collation by itself, because the column declares it,
    /// and that the keyset-paging index is built in that order too.
    /// </summary>
    /// <remarks>
    /// The titles are chosen so that the general Unicode order (accents are a second-level difference) and
    /// the Croatian alphabet (č, ć, đ, š, ž are letters of their own) agree; which of the two a server uses
    /// is I18N-04's to decide.
    /// </remarks>
    [Fact]
    public async Task MediaItems_OrderBySortTitle_SortsCroatianTitlesInLinguisticOrder()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await sqlite.OpenMigratedDatabaseAsync(cancellationToken);
        var libraryId = Guid.CreateVersion7();
        await connection.ExecuteAsync(new CommandDefinition(
            "INSERT INTO libraries (id, name, media_type, plugin_id, created_at, updated_at) VALUES (@libraryId, 'Filmovi', 'video', 'video', @now, @now)",
            new { libraryId, now = _now },
            cancellationToken: cancellationToken));
        const string Insert = """
            INSERT INTO media_items (id, library_id, kind, title, sort_title, external_ids, date_added, date_modified)
            VALUES (@id, @libraryId, 'movie', @title, @title, '{}', @now, @now)
            """;
        foreach (var title in new[] { "Zagor", "Čarobnjak iz Oza", "Dabar", "Šuma Striborova", "Tron", "Avatar", "Žena u pijesku", "Đavolja kičma", "Evita" })
        {
            await connection.ExecuteAsync(new CommandDefinition(Insert, new { id = Guid.CreateVersion7(), libraryId, title, now = _now }, cancellationToken: cancellationToken));
        }

        // Act
        var plain = await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT sort_title FROM media_items NOT INDEXED ORDER BY sort_title", cancellationToken: cancellationToken));
        var indexed = await connection.QueryAsync<string>(new CommandDefinition(
            "SELECT sort_title FROM media_items INDEXED BY media_items_library_sort_title_idx WHERE library_id = @libraryId AND parent_id IS NULL ORDER BY sort_title, id",
            new { libraryId },
            cancellationToken: cancellationToken));

        // Assert
        string[] expected = ["Avatar", "Čarobnjak iz Oza", "Dabar", "Đavolja kičma", "Evita", "Šuma Striborova", "Tron", "Zagor", "Žena u pijesku"];
        plain.Should().Equal(expected);
        indexed.Should().Equal(expected);
    }

    /// <summary>Verifies that the lower-casing function handles letters SQLite's own <c>lower()</c> leaves alone.</summary>
    [Fact]
    public async Task StratosLower_NonAsciiLetters_AreLowerCased()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await sqlite.OpenConnectionAsync(sqlite.CreateDatabase(), cancellationToken);

        // Act
        var row = await connection.QuerySingleAsync<(string Ours, string Builtin, string? Missing)>(new CommandDefinition(
            "SELECT stratos_lower('ČOKOLADA Šećer') AS ours, lower('ČOKOLADA') AS builtin, stratos_lower(NULL) AS missing",
            cancellationToken: cancellationToken));

        // Assert
        row.Ours.Should().Be("čokolada šećer");
        row.Builtin.Should().Be("Čokolada");
        row.Missing.Should().BeNull();
    }

    /// <summary>Verifies that a library name is unique whatever its casing for non-ASCII letters too.</summary>
    [Fact]
    public async Task Libraries_SameNonAsciiNameInOtherCasing_IsRejected()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await sqlite.OpenMigratedDatabaseAsync(cancellationToken);
        const string Sql = "INSERT INTO libraries (id, name, media_type, plugin_id, created_at, updated_at) VALUES (@id, @name, 'video', 'video', @now, @now)";
        await connection.ExecuteAsync(new CommandDefinition(Sql, new { id = Guid.CreateVersion7(), name = "Crtići", now = _now }, cancellationToken: cancellationToken));

        // Act
        var act = () => connection.ExecuteAsync(new CommandDefinition(Sql, new { id = Guid.CreateVersion7(), name = "CRTIĆI", now = _now }, cancellationToken: cancellationToken));

        // Assert
        var exception = (await act.Should().ThrowAsync<Microsoft.Data.Sqlite.SqliteException>()).Which;
        (await SqliteViolation.ReadAsync(exception, connection, cancellationToken))
            .Should().Be(new SqliteViolation(SqliteViolationKind.Unique, "libraries_name_key"));
    }
}
