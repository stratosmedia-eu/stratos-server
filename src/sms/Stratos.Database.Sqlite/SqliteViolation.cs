// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Microsoft.Data.Sqlite;

namespace Stratos.Database.Sqlite;

/// <summary>The kind of rule a statement broke.</summary>
internal enum SqliteViolationKind
{
    /// <summary>A unique index or a primary key.</summary>
    Unique,

    /// <summary>A foreign key.</summary>
    ForeignKey,

    /// <summary>A <c>CHECK</c> constraint.</summary>
    Check,

    /// <summary>A <c>NOT NULL</c> column.</summary>
    NotNull,
}

/// <summary>
/// The schema rule a failed statement broke, under the name the migrations give it. The names are the
/// same as in PostgreSQL, so both providers map one list of names to domain errors.
/// </summary>
/// <param name="Kind">The kind of rule.</param>
/// <param name="Constraint">
/// The name of the unique index or check, <c>{table}_pkey</c> for a primary key, or <c>null</c> for a
/// foreign key and a <c>NOT NULL</c> column: SQLite does not say which one failed.
/// </param>
internal sealed record SqliteViolation(SqliteViolationKind Kind, string? Constraint)
{
    private const int ConstraintError = 19;
    private const int CheckCode = 275;
    private const int ForeignKeyCode = 787;
    private const int NotNullCode = 1299;
    private const int PrimaryKeyCode = 1555;
    private const int UniqueCode = 2067;
    private const string DetailMarker = "constraint failed: ";

    /// <summary>Reads which rule a failed statement broke.</summary>
    /// <remarks>
    /// SQLite names a broken check and a broken expression index, but reports a broken unique index over
    /// plain columns as the list of those columns. The index with exactly those columns is then looked up
    /// in the schema, which costs one query on this failure path only.
    /// </remarks>
    /// <param name="exception">The error the statement failed with.</param>
    /// <param name="connection">The connection the statement ran on; it stays usable after a failed statement.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The broken rule, or <c>null</c> when the error is not a constraint violation.</returns>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static async Task<SqliteViolation?> ReadAsync(
        SqliteException exception,
        DbConnection connection,
        CancellationToken cancellationToken = default)
    {
        if (exception.SqliteErrorCode != ConstraintError)
        {
            return null;
        }

        var detail = GetDetail(exception.Message);
        return exception.SqliteExtendedErrorCode switch
        {
            CheckCode => new(SqliteViolationKind.Check, detail),
            ForeignKeyCode => new(SqliteViolationKind.ForeignKey, null),
            NotNullCode => new(SqliteViolationKind.NotNull, null),
            PrimaryKeyCode or UniqueCode => new(
                SqliteViolationKind.Unique,
                detail is null ? null : await FindUniqueIndexAsync(detail, connection, cancellationToken).ConfigureAwait(false)),
            _ => null,
        };
    }

    /// <summary>Cuts the part after "constraint failed: " out of the driver's message.</summary>
    private static string? GetDetail(string message)
    {
        var start = message.IndexOf(DetailMarker, StringComparison.Ordinal);
        return start < 0 ? null : message[(start + DetailMarker.Length)..].TrimEnd('.', '\'');
    }

    private static async Task<string?> FindUniqueIndexAsync(string detail, DbConnection connection, CancellationToken cancellationToken)
    {
        // An index on an expression is reported by its name: index 'libraries_name_key'.
        const string IndexMarker = "index '";
        if (detail.StartsWith(IndexMarker, StringComparison.Ordinal))
        {
            return detail[IndexMarker.Length..];
        }

        // Otherwise by its columns: media_items.root_id, media_items.path.
        var qualified = detail.Split(", ");
        var table = qualified[0][..qualified[0].IndexOf('.', StringComparison.Ordinal)];
        var columns = qualified.Select(name => name[(table.Length + 1)..]).ToArray();

        const string Sql = """
            SELECT indexes.name AS name, indexes.origin AS origin, columns.name AS column_name
            FROM pragma_index_list(@table) AS indexes
            JOIN pragma_index_info(indexes.name) AS columns
            WHERE indexes."unique" = 1
            ORDER BY indexes.seq, columns.seqno
            """;
        var rows = await connection.QueryAsync<(string Name, string Origin, string? ColumnName)>(
            new CommandDefinition(Sql, new { table }, cancellationToken: cancellationToken)).ConfigureAwait(false);

        var index = rows
            .GroupBy(row => (row.Name, row.Origin))
            .FirstOrDefault(group => group.Select(row => row.ColumnName).SequenceEqual(columns, StringComparer.OrdinalIgnoreCase));
        return index is null
            ? null
            : index.Key.Origin == "pk" ? $"{table}_pkey" : index.Key.Name;
    }
}
