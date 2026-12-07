// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using Dapper;

namespace Stratos.Database.Postgres.TypeHandlers;

/// <summary>
/// Maps <see cref="DateOnly"/> to the PostgreSQL <c>date</c> type. The driver returns a <c>date</c> as a
/// <see cref="DateTime"/> when Dapper asks for the value, so this handler turns it back.
/// </summary>
internal sealed class DateOnlyHandler : SqlMapper.TypeHandler<DateOnly>
{
    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, DateOnly value) => parameter.Value = value;

    /// <inheritdoc/>
    /// <exception cref="InvalidCastException">Thrown when the stored value is neither a date nor a date and time.</exception>
    public override DateOnly Parse(object value) => value switch
    {
        DateOnly date => date,
        DateTime dateTime => DateOnly.FromDateTime(dateTime),
        _ => throw new InvalidCastException($"Cannot read a date from {value.GetType()}."),
    };
}
