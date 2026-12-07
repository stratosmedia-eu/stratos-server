// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using System.Text.Json;
using Dapper;

namespace Stratos.Database.Sqlite.TypeHandlers;

/// <summary>
/// Maps a .NET array to a JSON array in a text column (<c>["4k","hdr"]</c>), which is how this provider
/// stores what PostgreSQL keeps in an array column.
/// </summary>
/// <remarks>
/// SQL reads the elements with <c>json_each</c>. As a parameter, the array is one JSON value, so a list
/// test is written <c>IN (SELECT value FROM json_each(@Ids))</c>.
/// </remarks>
/// <typeparam name="T">The element type.</typeparam>
internal sealed class JsonArrayHandler<T> : SqlMapper.TypeHandler<T[]>
{
    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, T[]? value)
    {
        parameter.DbType = DbType.String;
        parameter.Value = value is null ? DBNull.Value : JsonSerializer.Serialize(value);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidCastException">Thrown when the stored value is not text.</exception>
    /// <exception cref="JsonException">Thrown when the stored text is not a JSON array of <typeparamref name="T"/>.</exception>
    public override T[]? Parse(object value) => value is string text
        ? JsonSerializer.Deserialize<T[]>(text)
        : throw new InvalidCastException($"Cannot read a JSON array from {value.GetType()}.");
}
