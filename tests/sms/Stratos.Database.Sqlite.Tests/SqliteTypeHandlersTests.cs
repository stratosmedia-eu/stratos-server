// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using Microsoft.Data.Sqlite;
using Stratos.Core.Items;
using Stratos.Database.Sqlite.TypeHandlers;

namespace Stratos.Database.Sqlite.Tests;

/// <summary>Tests the Dapper type handlers without a database.</summary>
public sealed class SqliteTypeHandlersTests
{
    /// <summary>Verifies that a UUID is sent as lower-case text, whatever the driver's own default.</summary>
    [Fact]
    public void GuidSetValue_AnyGuid_SendsLowerCaseText()
    {
        // Arrange
        var parameter = new SqliteParameter();

        // Act
        new GuidHandler().SetValue(parameter, Guid.Parse("0199C5F2-7B1E-7C3A-9F0E-3B2A1C4D5E6F"));

        // Assert
        parameter.DbType.Should().Be(DbType.String);
        parameter.Value.Should().Be("0199c5f2-7b1e-7c3a-9f0e-3b2a1c4d5e6f");
    }

    /// <summary>Verifies that UUIDv7 keys keep their order of creation as text, which <c>ORDER BY id</c> relies on.</summary>
    [Fact]
    public void GuidSetValue_UuidV7Keys_KeepCreationOrderAsText()
    {
        // Arrange
        var start = new DateTimeOffset(2026, 10, 11, 12, 0, 0, TimeSpan.Zero);
        var keys = Enumerable.Range(0, 300).Select(index => Guid.CreateVersion7(start.AddMilliseconds(index * 37))).ToArray();
        var handler = new GuidHandler();

        // Act
        var texts = keys.Select(key =>
        {
            var parameter = new SqliteParameter();
            handler.SetValue(parameter, key);
            return (string)parameter.Value!;
        }).ToArray();

        // Assert
        texts.Should().BeInAscendingOrder(StringComparer.Ordinal);
    }

    /// <summary>Verifies that anything but a canonical UUID text is rejected instead of being guessed at.</summary>
    /// <param name="stored">The stored value.</param>
    [Theory]
    [InlineData("not-a-uuid")]
    [InlineData("0199c5f27b1e7c3a9f0e3b2a1c4d5e6f")]
    public void GuidParse_OtherText_Throws(string stored)
    {
        // Arrange
        var handler = new GuidHandler();

        // Act
        var act = () => handler.Parse(stored);

        // Assert
        act.Should().Throw<FormatException>();
    }

    /// <summary>Verifies that a timestamp with a local offset is sent as the same instant in UTC, in the fixed format.</summary>
    [Fact]
    public void UtcDateTimeOffsetSetValue_LocalOffset_SendsUtcText()
    {
        // Arrange
        var parameter = new SqliteParameter();
        var local = new DateTimeOffset(2026, 10, 10, 14, 30, 0, TimeSpan.FromHours(2));

        // Act
        new UtcDateTimeOffsetHandler().SetValue(parameter, local);

        // Assert
        parameter.DbType.Should().Be(DbType.String);
        parameter.Value.Should().Be("2026-10-10T12:30:00.000000Z");
    }

    /// <summary>
    /// Verifies that the stored text sorts in time order, which the schema's checks and every
    /// <c>ORDER BY</c> on a timestamp rely on.
    /// </summary>
    [Fact]
    public void UtcDateTimeOffsetSetValue_LaterInstant_SortsLaterAsText()
    {
        // Arrange
        var handler = new UtcDateTimeOffsetHandler();
        DateTimeOffset[] instants =
        [
            new(999, 12, 31, 23, 59, 59, TimeSpan.Zero),
            new(2026, 1, 9, 23, 59, 59, 999, TimeSpan.Zero),
            new(2026, 1, 10, 0, 0, 0, TimeSpan.Zero),
            new(2026, 1, 10, 0, 0, 0, 0, 1, TimeSpan.Zero),
            new(2026, 1, 10, 1, 0, 0, TimeSpan.FromHours(-2)),
            new(2026, 10, 2, 0, 0, 0, TimeSpan.Zero),
        ];

        // Act
        var texts = instants.Select(instant =>
        {
            var parameter = new SqliteParameter();
            handler.SetValue(parameter, instant);
            return (string)parameter.Value!;
        }).ToArray();

        // Assert
        texts.Should().BeInAscendingOrder(StringComparer.Ordinal).And.OnlyContain(text => text.Length == 27);
    }

    /// <summary>Verifies that stored text is read as a UTC <see cref="DateTimeOffset"/> with its microseconds.</summary>
    [Fact]
    public void UtcDateTimeOffsetParse_StoredText_ReturnsUtcOffset()
    {
        // Act
        var parsed = new UtcDateTimeOffsetHandler().Parse("2026-10-10T12:30:00.123456Z");

        // Assert
        parsed.Should().Be(new DateTimeOffset(2026, 10, 10, 12, 30, 0, 123, 456, TimeSpan.Zero));
        parsed.Offset.Should().Be(TimeSpan.Zero);
    }

    /// <summary>Verifies that text in another format is rejected: it would break the text ordering.</summary>
    /// <param name="stored">The stored text.</param>
    [Theory]
    [InlineData("2026-10-10 12:30:00")]
    [InlineData("2026-10-10T12:30:00Z")]
    [InlineData("2026-10-10T14:30:00.000000+02:00")]
    public void UtcDateTimeOffsetParse_OtherFormat_Throws(string stored)
    {
        // Arrange
        var handler = new UtcDateTimeOffsetHandler();

        // Act
        var act = () => handler.Parse(stored);

        // Assert
        act.Should().Throw<FormatException>();
    }

    /// <summary>Verifies that a value of another type is rejected by every handler instead of being guessed at.</summary>
    [Fact]
    public void Parse_NotText_Throws()
    {
        // Arrange
        Action[] acts =
        [
            () => new GuidHandler().Parse(42L),
            () => new UtcDateTimeOffsetHandler().Parse(42L),
            () => new JsonArrayHandler<string>().Parse(42L),
            () => new ExternalIdsHandler().Parse(42L),
        ];

        // Act and assert
        acts.Should().AllSatisfy(act => act.Should().Throw<InvalidCastException>());
    }

    /// <summary>Verifies that an array is sent as a JSON array, and a missing array as NULL.</summary>
    [Fact]
    public void JsonArraySetValue_Array_SendsJsonText()
    {
        // Arrange
        var parameter = new SqliteParameter();
        var missing = new SqliteParameter();
        var handler = new JsonArrayHandler<Guid>();

        // Act
        handler.SetValue(parameter, [Guid.Parse("0199C5F2-7B1E-7C3A-9F0E-3B2A1C4D5E6F")]);
        handler.SetValue(missing, null);

        // Assert
        parameter.Value.Should().Be("""["0199c5f2-7b1e-7c3a-9f0e-3b2a1c4d5e6f"]""");
        missing.Value.Should().Be(DBNull.Value);
    }

    /// <summary>Verifies that external IDs are sent as a JSON object and read back as the same value.</summary>
    [Fact]
    public void ExternalIdsHandler_Value_RoundTripsAsJsonObject()
    {
        // Arrange
        var parameter = new SqliteParameter();
        var handler = new ExternalIdsHandler();
        var externalIds = ExternalIds.Create([new("tmdb", "603"), new("imdb", "tt0133093")]).Value;

        // Act
        handler.SetValue(parameter, externalIds);
        var parsed = handler.Parse(parameter.Value!);

        // Assert
        parameter.Value.Should().BeOfType<string>().Which.Should().StartWith("{");
        parsed.Should().Be(externalIds);
    }

    /// <summary>Verifies that stored external IDs that break the domain's rules are reported as corrupt data.</summary>
    [Fact]
    public void ExternalIdsParse_InvalidStoredValue_Throws()
    {
        // Arrange
        var handler = new ExternalIdsHandler();

        // Act
        var act = () => handler.Parse("""{"": "603"}""");

        // Assert
        act.Should().Throw<InvalidDataException>();
    }
}
