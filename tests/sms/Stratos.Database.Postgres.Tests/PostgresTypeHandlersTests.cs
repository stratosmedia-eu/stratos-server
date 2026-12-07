// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Npgsql;
using NpgsqlTypes;
using Stratos.Core.Items;
using Stratos.Database.Postgres.TypeHandlers;

namespace Stratos.Database.Postgres.Tests;

/// <summary>Tests the Dapper type handlers without a database.</summary>
public sealed class PostgresTypeHandlersTests
{
    /// <summary>Verifies that a timestamp with a local offset is sent as the same instant in UTC.</summary>
    [Fact]
    public void UtcDateTimeOffsetSetValue_LocalOffset_SendsUtcTimestamptz()
    {
        // Arrange
        var parameter = new NpgsqlParameter();
        var local = new DateTimeOffset(2026, 10, 10, 14, 30, 0, TimeSpan.FromHours(2));

        // Act
        new UtcDateTimeOffsetHandler().SetValue(parameter, local);

        // Assert
        parameter.NpgsqlDbType.Should().Be(NpgsqlDbType.TimestampTz);
        parameter.Value.Should().Be(local).And.BeOfType<DateTimeOffset>().Which.Offset.Should().Be(TimeSpan.Zero);
    }

    /// <summary>Verifies that the UTC <see cref="DateTime"/> Npgsql returns is read as a UTC <see cref="DateTimeOffset"/>.</summary>
    [Fact]
    public void UtcDateTimeOffsetParse_UtcDateTime_ReturnsUtcOffset()
    {
        // Arrange
        var stored = new DateTime(2026, 10, 10, 12, 30, 0, DateTimeKind.Utc);

        // Act
        var parsed = new UtcDateTimeOffsetHandler().Parse(stored);

        // Assert
        parsed.Should().Be(new DateTimeOffset(2026, 10, 10, 12, 30, 0, TimeSpan.Zero));
    }

    /// <summary>Verifies that a value of another type is rejected instead of being guessed at.</summary>
    [Fact]
    public void UtcDateTimeOffsetParse_OtherType_Throws()
    {
        // Arrange
        var handler = new UtcDateTimeOffsetHandler();

        // Act
        var act = () => handler.Parse("2026-10-10");

        // Assert
        act.Should().Throw<InvalidCastException>();
    }

    /// <summary>Verifies that an array parameter is typed as a PostgreSQL array of its element type.</summary>
    [Fact]
    public void ArraySetValue_GuidArray_SendsUuidArray()
    {
        // Arrange
        var parameter = new NpgsqlParameter();
        Guid[] ids = [Guid.CreateVersion7()];

        // Act
        new ArrayHandler<Guid>(NpgsqlDbType.Uuid).SetValue(parameter, ids);

        // Assert
        parameter.NpgsqlDbType.Should().Be(NpgsqlDbType.Array | NpgsqlDbType.Uuid);
        parameter.Value.Should().BeSameAs(ids);
    }

    /// <summary>Verifies that a missing array is sent as a typed NULL.</summary>
    [Fact]
    public void ArraySetValue_Null_SendsDbNull()
    {
        // Arrange
        var parameter = new NpgsqlParameter();

        // Act
        new ArrayHandler<string>(NpgsqlDbType.Text).SetValue(parameter, null);

        // Assert
        parameter.NpgsqlDbType.Should().Be(NpgsqlDbType.Array | NpgsqlDbType.Text);
        parameter.Value.Should().Be(DBNull.Value);
    }

    /// <summary>Verifies that external IDs are sent as a jsonb object and read back as the same set.</summary>
    [Fact]
    public void ExternalIds_SetValueThenParse_ReturnsTheSameSet()
    {
        // Arrange
        var handler = new ExternalIdsHandler();
        var parameter = new NpgsqlParameter();
        var externalIds = ExternalIds.Create([new("tmdb", "603"), new("imdb", "tt0133093")]).Value;

        // Act
        handler.SetValue(parameter, externalIds);
        var parsed = handler.Parse(parameter.Value!);

        // Assert
        parameter.NpgsqlDbType.Should().Be(NpgsqlDbType.Jsonb);
        parsed.Should().Be(externalIds);
    }

    /// <summary>Verifies that stored external IDs that break the domain rules are reported as corrupt data.</summary>
    [Fact]
    public void ExternalIdsParse_InvalidProviderKey_Throws()
    {
        // Arrange
        var handler = new ExternalIdsHandler();

        // Act
        var act = () => handler.Parse("""{"Not A Key": "1"}""");

        // Assert
        act.Should().Throw<InvalidDataException>();
    }
}
