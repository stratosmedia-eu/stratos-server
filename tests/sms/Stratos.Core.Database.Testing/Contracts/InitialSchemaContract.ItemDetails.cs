// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using AwesomeAssertions.Execution;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The rules of migrations 0044 and 0045 (VID-08.1 and VID-08.4): the item details and the stream details that the database
/// itself refuses. The same constraint names hold on every provider.
/// </summary>
public abstract partial class InitialSchemaContract
{
    /// <summary>Verifies that an item with every stored detail, and its child rows, is stored and read back unchanged.</summary>
    [Fact]
    public async Task ItemDetails_AllFieldsAndChildRows_ReadBackUnchanged()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var libraryId = await InsertLibraryAsync(connection, "Series");
        var itemId = await InsertItemAsync(connection, libraryId);
        const string UpdateSql = """
            UPDATE media_items
            SET first_air_date = '2008-01-20', last_air_date = '2013-09-29', episode_air_date = '2009-02-15', series_status = 'ended',
                original_language = 'en', edition = 'Director''s Cut', popularity = 41.5, vote_count = 9000
            WHERE id = @itemId
            """;
        const string CountriesSql = "INSERT INTO media_item_production_countries (media_item_id, country) VALUES (@itemId, 'US')";
        const string CompaniesSql = "INSERT INTO media_item_companies (media_item_id, kind, position, name) VALUES (@itemId, 'network', 0, 'AMC')";
        const string KeywordsSql = "INSERT INTO media_item_keywords (media_item_id, keyword) VALUES (@itemId, 'meth')";
        // Dates are compared in SQL: PostgreSQL returns a date as a DateTime, SQLite as text.
        const string DatesSql = """
            SELECT COUNT(*) FROM media_items
            WHERE id = @itemId AND first_air_date = '2008-01-20' AND last_air_date = '2013-09-29' AND episode_air_date = '2009-02-15'
            """;
        const string ReadSql = """
            SELECT series_status AS SeriesStatus, original_language AS OriginalLanguage, edition AS Edition,
                   popularity AS Popularity, vote_count AS VoteCount
            FROM media_items WHERE id = @itemId
            """;

        // Act
        await ExecuteAsync(connection, UpdateSql, new { itemId });
        await ExecuteAsync(connection, CountriesSql, new { itemId });
        await ExecuteAsync(connection, CompaniesSql, new { itemId });
        await ExecuteAsync(connection, KeywordsSql, new { itemId });
        var row = (await QueryAsync<ItemDetailsRow>(connection, ReadSql, new { itemId })).Single();
        var datesMatch = (await QueryAsync<long>(connection, DatesSql, new { itemId })).Single();
        var childRows = (await QueryAsync<long>(connection, """
            SELECT (SELECT COUNT(*) FROM media_item_production_countries WHERE media_item_id = @itemId)
                 + (SELECT COUNT(*) FROM media_item_companies WHERE media_item_id = @itemId)
                 + (SELECT COUNT(*) FROM media_item_keywords WHERE media_item_id = @itemId)
            """, new { itemId })).Single();

        // Assert
        using var scope = new AssertionScope();
        datesMatch.Should().Be(1);
        childRows.Should().Be(3);
        row.SeriesStatus.Should().Be("ended");
        row.OriginalLanguage.Should().Be("en");
        row.Edition.Should().Be("Director's Cut");
        row.Popularity.Should().Be(41.5);
        row.VoteCount.Should().Be(9000);
    }

    /// <summary>Verifies that a series status other than continuing or ended is refused.</summary>
    [Fact]
    public async Task MediaItems_UnknownSeriesStatus_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Series"));
        const string Sql = "UPDATE media_items SET series_status = 'cancelled' WHERE id = @itemId";

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_items_series_status_known");
    }

    /// <summary>Verifies that the last air date cannot come before the first one.</summary>
    [Fact]
    public async Task MediaItems_LastAirBeforeFirstAir_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Series"));
        const string Sql = "UPDATE media_items SET first_air_date = '2010-01-01', last_air_date = '2009-01-01' WHERE id = @itemId";

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_items_air_dates_in_order");
    }

    /// <summary>
    /// Verifies that an impossible calendar date is refused by every provider: PostgreSQL by its <c>date</c> type,
    /// SQLite by the <c>date()</c> round trip in the column check. The row stays as it was.
    /// </summary>
    /// <param name="column">The date column being written.</param>
    /// <param name="date">A date of the right shape that is not on the calendar: a month over 12, a day over 31,
    /// a day the month does not have, or 29 February in a common year.</param>
    [Theory]
    [InlineData("release_date", "2026-19-39")]
    [InlineData("release_date", "2026-13-01")]
    [InlineData("release_date", "2026-12-32")]
    [InlineData("first_air_date", "2026-02-31")]
    [InlineData("first_air_date", "2026-04-31")]
    [InlineData("last_air_date", "2026-02-29")]
    [InlineData("last_air_date", "2026-00-10")]
    [InlineData("episode_air_date", "2026-02-31")]
    public async Task MediaItems_ImpossibleDate_IsRejected(string column, string date)
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Movies"));
        var sql = $"UPDATE media_items SET {column} = @date WHERE id = @itemId";
        var countSql = $"SELECT COUNT(*) FROM media_items WHERE id = @itemId AND {column} IS NULL";

        // Act
        var act = () => ExecuteAsync(connection, sql, new { date, itemId });

        // Assert
        // PostgreSQL reports a bad date as a data error, not as a named check, so the two providers agree on the
        // refusal and on the unchanged row, not on a constraint name.
        await act.Should().ThrowAsync<DbException>();
        (await QueryAsync<long>(connection, countSql, new { itemId })).Single().Should().Be(1);
    }

    /// <summary>Verifies that a leap day is a valid date, so the calendar check does not refuse it.</summary>
    [Fact]
    public async Task MediaItems_LeapDay_IsStored()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Movies"));
        const string Sql = "UPDATE media_items SET release_date = '2024-02-29' WHERE id = @itemId";
        const string CountSql = "SELECT COUNT(*) FROM media_items WHERE id = @itemId AND release_date = '2024-02-29'";

        // Act
        await ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        (await QueryAsync<long>(connection, CountSql, new { itemId })).Single().Should().Be(1);
    }

    /// <summary>Verifies that the original language is a lower-case ISO 639 code, here an upper-case one.</summary>
    [Fact]
    public async Task MediaItems_UpperCaseOriginalLanguage_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Movies"));
        const string Sql = "UPDATE media_items SET original_language = 'EN' WHERE id = @itemId";

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_items_original_language_format");
    }

    /// <summary>Verifies that a production country is an upper-case two-letter code.</summary>
    [Fact]
    public async Task MediaItemProductionCountries_LowerCaseCode_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Movies"));
        const string Sql = "INSERT INTO media_item_production_countries (media_item_id, country) VALUES (@itemId, 'us')";

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_item_production_countries_country_is_code");
    }

    /// <summary>Verifies that a company is a studio or a network, and nothing else.</summary>
    [Fact]
    public async Task MediaItemCompanies_UnknownKind_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Movies"));
        const string Sql = "INSERT INTO media_item_companies (media_item_id, kind, position, name) VALUES (@itemId, 'distributor', 0, 'Acme')";

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_item_companies_kind_known");
    }

    /// <summary>Verifies that the colour range of a video stream is limited or full, not the ffprobe word tv.</summary>
    [Fact]
    public async Task MediaStreams_ColourRangeOtherThanLimitedOrFull_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Movies"));
        const string Sql = """
            INSERT INTO media_streams (media_item_id, stream_index, kind, codec, is_default, is_forced, color_range)
            VALUES (@itemId, 0, 'video', 'hevc', true, false, 'tv')
            """;

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_streams_color_range_known");
    }

    /// <summary>Verifies that a colour primaries value is refused on an audio stream.</summary>
    [Fact]
    public async Task MediaStreams_ColourFieldOnAudioStream_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Movies"));
        const string Sql = """
            INSERT INTO media_streams (media_item_id, stream_index, kind, codec, is_default, is_forced, color_primaries)
            VALUES (@itemId, 1, 'audio', 'aac', true, false, 'bt709')
            """;

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_streams_color_primaries_on_video");
    }

    /// <summary>Verifies that the channel layout is refused on a video stream.</summary>
    [Fact]
    public async Task MediaStreams_ChannelLayoutOnVideoStream_IsRejected()
    {
        // Arrange
        await using var connection = await OpenMigratedDatabaseAsync();
        var itemId = await InsertItemAsync(connection, await InsertLibraryAsync(connection, "Movies"));
        const string Sql = """
            INSERT INTO media_streams (media_item_id, stream_index, kind, codec, is_default, is_forced, channel_layout)
            VALUES (@itemId, 0, 'video', 'hevc', true, false, '5.1')
            """;

        // Act
        var act = () => ExecuteAsync(connection, Sql, new { itemId });

        // Assert
        await ShouldViolateAsync(connection, act, ViolationKind.Check, "media_streams_channel_layout_on_audio");
    }

    /// <summary>The 0044 item columns that are read back as plain values, as the test reads them.</summary>
    private sealed class ItemDetailsRow
    {
        /// <summary>Gets the series status as stored.</summary>
        public string? SeriesStatus { get; init; }

        /// <summary>Gets the original language as stored.</summary>
        public string? OriginalLanguage { get; init; }

        /// <summary>Gets the edition as stored.</summary>
        public string? Edition { get; init; }

        /// <summary>Gets the popularity as stored.</summary>
        public double? Popularity { get; init; }

        /// <summary>Gets the vote count as stored.</summary>
        public int? VoteCount { get; init; }
    }
}
