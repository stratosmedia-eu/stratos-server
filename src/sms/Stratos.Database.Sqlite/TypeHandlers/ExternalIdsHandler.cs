// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using System.Text.Json;
using Dapper;
using Stratos.Core.Items;

namespace Stratos.Database.Sqlite.TypeHandlers;

/// <summary>
/// Maps <see cref="ExternalIds"/> to a JSON object of provider key and identifier in a text column
/// (<c>{"tmdb":"603","imdb":"tt0133093"}</c>).
/// </summary>
internal sealed class ExternalIdsHandler : SqlMapper.TypeHandler<ExternalIds>
{
    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, ExternalIds? value)
    {
        parameter.DbType = DbType.String;
        parameter.Value = value is null ? DBNull.Value : JsonSerializer.Serialize(value.Values);
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidCastException">Thrown when the stored value is not text.</exception>
    /// <exception cref="InvalidDataException">Thrown when the stored value breaks the rules of external IDs.</exception>
    public override ExternalIds Parse(object value)
    {
        if (value is not string text)
        {
            throw new InvalidCastException($"Cannot read external IDs from {value.GetType()}.");
        }

        var result = ExternalIds.Create(JsonSerializer.Deserialize<Dictionary<string, string>>(text));
        return result.IsSuccess
            ? result.Value
            : throw new InvalidDataException($"Stored external IDs are invalid: {result.Error}");
    }
}
