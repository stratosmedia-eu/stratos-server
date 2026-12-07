// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using Dapper;
using Npgsql;
using NpgsqlTypes;

namespace Stratos.Database.Postgres.TypeHandlers;

/// <summary>
/// Maps <see cref="DateTimeOffset"/> to <c>timestamptz</c>, always in UTC (DECISIONS.md D-09).
/// </summary>
/// <remarks>
/// Npgsql accepts only UTC offsets for <c>timestamptz</c> and returns the column as a UTC
/// <see cref="DateTime"/>, which Dapper cannot convert to a <see cref="DateTimeOffset"/> by itself.
/// </remarks>
internal sealed class UtcDateTimeOffsetHandler : SqlMapper.TypeHandler<DateTimeOffset>
{
    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, DateTimeOffset value)
    {
        var npgsqlParameter = (NpgsqlParameter)parameter;
        npgsqlParameter.NpgsqlDbType = NpgsqlDbType.TimestampTz;
        npgsqlParameter.Value = value.ToUniversalTime();
    }

    /// <inheritdoc/>
    public override DateTimeOffset Parse(object value) => value switch
    {
        DateTimeOffset offset => offset.ToUniversalTime(),
        DateTime dateTime => new DateTimeOffset(DateTime.SpecifyKind(dateTime, DateTimeKind.Utc)),
        _ => throw new InvalidCastException($"Cannot read a timestamptz from {value.GetType()}."),
    };
}
