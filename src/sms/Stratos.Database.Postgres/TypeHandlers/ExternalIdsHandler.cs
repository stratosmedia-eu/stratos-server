// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using System.Text.Json;
using Dapper;
using Npgsql;
using NpgsqlTypes;
using Stratos.Core.Items;

namespace Stratos.Database.Postgres.TypeHandlers;

/// <summary>
/// Maps <see cref="ExternalIds"/> to a <c>jsonb</c> object of provider key and identifier
/// (<c>{"tmdb": "603", "imdb": "tt0133093"}</c>).
/// </summary>
internal sealed class ExternalIdsHandler : SqlMapper.TypeHandler<ExternalIds>
{
    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, ExternalIds? value)
    {
        var npgsqlParameter = (NpgsqlParameter)parameter;
        npgsqlParameter.NpgsqlDbType = NpgsqlDbType.Jsonb;
        npgsqlParameter.Value = value is null ? DBNull.Value : JsonSerializer.Serialize(value.Values);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidDataException">Thrown when the stored value breaks the rules of external IDs.</exception>
    public override ExternalIds Parse(object value)
    {
        var pairs = JsonSerializer.Deserialize<Dictionary<string, string>>((string)value);
        var result = ExternalIds.Create(pairs);
        return result.IsSuccess
            ? result.Value
            : throw new InvalidDataException($"Stored external IDs are invalid: {result.Error}");
    }
}
