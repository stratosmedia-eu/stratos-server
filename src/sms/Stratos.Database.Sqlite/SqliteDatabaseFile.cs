// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using Microsoft.Data.Sqlite;

namespace Stratos.Database.Sqlite;

/// <summary>Prepares a database file once per server start, before the first connection is handed out.</summary>
internal static class SqliteDatabaseFile
{
    /// <summary>
    /// Creates the file's folder, switches the file to the write-ahead log, and rebuilds the indexes that
    /// use <see cref="SqliteText.Collation"/> when the collation data changed since they were built.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The write-ahead log lets readers and one writer work at the same time, which a server with several
    /// viewers needs. The setting is stored in the file.
    /// </para>
    /// <para>
    /// The collation comes from the machine's ICU library. An index is only correct for the order it was
    /// built with, so the version is kept in the file (<c>PRAGMA user_version</c>, which Stratos uses for
    /// nothing else) and a change, for example after an operating system upgrade, rebuilds those indexes.
    /// </para>
    /// </remarks>
    /// <param name="connectionString">The configured connection string.</param>
    /// <returns><c>true</c> when the indexes were rebuilt.</returns>
    /// <exception cref="SqliteException">Thrown when the database file cannot be opened or changed.</exception>
    public static bool Prepare(string connectionString)
    {
        SqliteConnections.EnsureDirectory(connectionString);

        // Not from the pool: REINDEX by collation only rebuilds the indexes the connection knows of, and a
        // reused connection does not notice tables that were created since it last read the schema.
        using var connection = SqliteConnections.Open(connectionString, pooled: false);

        Execute(connection, "PRAGMA journal_mode = WAL");

        var current = SqliteText.CollationVersion;
        var stored = Convert.ToInt32(Execute(connection, "PRAGMA user_version"), CultureInfo.InvariantCulture);
        if (stored == current)
        {
            return false;
        }

        // Neither statement takes parameters; both values are the provider's own.
        Execute(connection, $"REINDEX {SqliteText.Collation}");
        Execute(connection, string.Create(CultureInfo.InvariantCulture, $"PRAGMA user_version = {current}"));
        return true;
    }

    private static object? Execute(SqliteConnection connection, string sql)
    {
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }
}
