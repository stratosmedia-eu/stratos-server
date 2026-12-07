// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Microsoft.Data.Sqlite;

namespace Stratos.Database.Sqlite;

/// <summary>Tells whether a failed statement broke a named unique rule, by the names the migrations give the rules.</summary>
internal static class SqliteConflict
{
    /// <summary>Reads which unique rule a failed statement broke.</summary>
    /// <param name="exception">The error the statement failed with.</param>
    /// <param name="connection">The connection the statement ran on.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The name of the unique index or <c>{table}_pkey</c>, or <c>null</c> when the error is another kind of failure.</returns>
    public static async Task<string?> GetUniqueRuleAsync(SqliteException exception, DbConnection connection, CancellationToken cancellationToken)
    {
        var violation = await SqliteViolation.ReadAsync(exception, connection, cancellationToken).ConfigureAwait(false);
        return violation is { Kind: SqliteViolationKind.Unique } ? violation.Constraint : null;
    }
}
