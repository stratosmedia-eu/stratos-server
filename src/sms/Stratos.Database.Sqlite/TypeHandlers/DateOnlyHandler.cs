// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using System.Globalization;
using Dapper;

namespace Stratos.Database.Sqlite.TypeHandlers;

/// <summary>
/// Maps <see cref="DateOnly"/> to text as <c>yyyy-MM-dd</c>, the form a SQLite date column uses (README.md, dates).
/// </summary>
internal sealed class DateOnlyHandler : SqlMapper.TypeHandler<DateOnly>
{
    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, DateOnly value)
    {
        parameter.DbType = DbType.String;
        parameter.Value = value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidCastException">Thrown when the stored value is not text.</exception>
    /// <exception cref="FormatException">Thrown when the stored text is not a date.</exception>
    public override DateOnly Parse(object value) => value is string text
        ? DateOnly.ParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture)
        : throw new InvalidCastException($"Cannot read a date from {value.GetType()}.");
}
