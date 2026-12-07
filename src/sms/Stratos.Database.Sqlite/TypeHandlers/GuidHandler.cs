// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data;
using Dapper;

namespace Stratos.Database.Sqlite.TypeHandlers;

/// <summary>
/// Maps <see cref="Guid"/> to text in the canonical lower-case form
/// (<c>0199c5f2-7b1e-7c3a-9f0e-3b2a1c4d5e6f</c>).
/// </summary>
/// <remarks>
/// The driver would write upper-case text. Lower case is what every other part of Stratos prints, and for
/// UUIDv7 keys its text order is the order of creation, as the byte order is in PostgreSQL.
/// </remarks>
internal sealed class GuidHandler : SqlMapper.TypeHandler<Guid>
{
    /// <inheritdoc/>
    public override void SetValue(IDbDataParameter parameter, Guid value)
    {
        parameter.DbType = DbType.String;
        parameter.Value = value.ToString("D");
    }

    /// <inheritdoc/>
    /// <exception cref="InvalidCastException">Thrown when the stored value is not text.</exception>
    /// <exception cref="FormatException">Thrown when the stored text is not a UUID.</exception>
    public override Guid Parse(object value) => value is string text
        ? Guid.ParseExact(text, "D")
        : throw new InvalidCastException($"Cannot read a UUID from {value.GetType()}.");
}
