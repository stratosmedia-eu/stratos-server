// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using Dapper;
using Npgsql;
using NpgsqlTypes;

namespace Stratos.Database.Postgres.TypeHandlers;

/// <summary>Maps a .NET array to a PostgreSQL array column (<c>uuid[]</c>, <c>text[]</c>).</summary>
/// <typeparam name="T">The element type.</typeparam>
/// <param name="elementType">The PostgreSQL type of one element.</param>
internal sealed class ArrayHandler<T>(NpgsqlDbType elementType) : SqlMapper.TypeHandler<T[]>
{
    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, T[]? value)
    {
        var npgsqlParameter = (NpgsqlParameter)parameter;
        npgsqlParameter.NpgsqlDbType = NpgsqlDbType.Array | elementType;
        npgsqlParameter.Value = (object?)value ?? DBNull.Value;
    }

    /// <inheritdoc/>
    public override T[]? Parse(object value) => (T[])value;
}
