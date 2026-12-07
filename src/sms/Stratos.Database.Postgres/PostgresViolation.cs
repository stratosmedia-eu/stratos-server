// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Npgsql;

namespace Stratos.Database.Postgres;

/// <summary>Tells which schema rule a failed statement broke, by the names the migrations give the rules.</summary>
internal static class PostgresViolation
{
    /// <summary>Checks whether a statement failed on a unique index or constraint.</summary>
    /// <param name="exception">The error the statement failed with.</param>
    /// <param name="constraint">The name of the unique index or constraint.</param>
    /// <returns><c>true</c> when that rule was broken.</returns>
    public static bool IsUnique(PostgresException exception, string constraint) =>
        exception.SqlState == PostgresErrorCodes.UniqueViolation
        && string.Equals(exception.ConstraintName, constraint, StringComparison.Ordinal);
}
