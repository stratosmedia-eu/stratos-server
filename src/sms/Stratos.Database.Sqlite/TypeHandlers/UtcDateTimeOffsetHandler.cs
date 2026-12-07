// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using System.Globalization;
using Dapper;

namespace Stratos.Database.Sqlite.TypeHandlers;

/// <summary>
/// Maps <see cref="DateTimeOffset"/> to ISO 8601 text in UTC with microseconds
/// (<c>2026-10-10T12:30:00.000000Z</c>), always the same 27 characters (DECISIONS.md D-09).
/// </summary>
/// <remarks>
/// The fixed width makes the text order the order in time, so SQL can compare and sort timestamps as they
/// are. Microseconds are what PostgreSQL keeps, so a value reads back the same from both providers.
/// </remarks>
internal sealed class UtcDateTimeOffsetHandler : SqlMapper.TypeHandler<DateTimeOffset>
{
    /// <summary>The stored format.</summary>
    public const string Format = "yyyy-MM-dd'T'HH:mm:ss.ffffff'Z'";

    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, DateTimeOffset value)
    {
        parameter.DbType = DbType.String;
        parameter.Value = value.UtcDateTime.ToString(Format, CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidCastException">Thrown when the stored value is not text.</exception>
    /// <exception cref="FormatException">Thrown when the stored text is not in <see cref="Format"/>.</exception>
    public override DateTimeOffset Parse(object value) => value is string text
        ? DateTimeOffset.ParseExact(text, Format, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal)
        : throw new InvalidCastException($"Cannot read a timestamp from {value.GetType()}.");
}
