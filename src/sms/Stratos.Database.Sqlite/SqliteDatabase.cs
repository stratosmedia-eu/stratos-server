// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Data.Sqlite;
using Stratos.Core.Database;

namespace Stratos.Database.Sqlite;

/// <summary>The SQLite database provider, as the host selects it (DECISIONS.md D-15).</summary>
public static class SqliteDatabase
{
    /// <summary>The value of <c>Database:Provider</c> that selects SQLite.</summary>
    public const string ProviderName = "sqlite";

    /// <summary>The folder below the data directory that holds the database file and its WAL files.</summary>
    public const string FolderName = "database";

    /// <summary>The name of the database file.</summary>
    public const string FileName = "stratos.db";

    /// <summary>Gets the registration to pass to <c>AddStratosDatabase</c>.</summary>
    public static DatabaseProviderRegistration Provider { get; } =
        new(ProviderName, services => services.AddStratosSqlite());

    /// <summary>
    /// Gets the connection string of the zero-setup install (DECISIONS.md D-15): one file below the server's
    /// data directory. The host uses it when SQLite is the provider and no connection string is configured.
    /// </summary>
    /// <param name="dataDirectory">The server's data directory.</param>
    /// <returns>A connection string for <c>{dataDirectory}/database/stratos.db</c>.</returns>
    public static string GetDefaultConnectionString(string dataDirectory)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataDirectory);

        return new SqliteConnectionStringBuilder { DataSource = Path.Combine(dataDirectory, FolderName, FileName) }.ConnectionString;
    }

    /// <summary>
    /// Writes a consistent copy of the database to a new file while the server may be using it (<c>VACUUM INTO</c>; the
    /// write-ahead log is folded in). The provider's collations are registered, which a plain connection lacks.
    /// </summary>
    /// <param name="connectionString">The configured connection string of the database to copy.</param>
    /// <param name="targetFile">The new file; it must not exist.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the copy is written.</returns>
    /// <exception cref="SqliteException">Thrown when the database cannot be read or the file cannot be written.</exception>
    public static async Task SnapshotAsync(string connectionString, string targetFile, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(connectionString);
        ArgumentException.ThrowIfNullOrWhiteSpace(targetFile);

        await using var connection = await SqliteConnections.OpenAsync(connectionString, cancellationToken).ConfigureAwait(false);
        await using var command = connection.CreateCommand();
        command.CommandText = "VACUUM INTO $target";
        command.Parameters.AddWithValue("$target", targetFile);
        await command.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <summary>Writes a consistent copy of a database file to a new file (see <see cref="SnapshotAsync"/>), without a pooled connection.</summary>
    /// <param name="databaseFile">The database file to copy.</param>
    /// <param name="targetFile">The new file; it must not exist.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>A task that completes when the copy is written.</returns>
    /// <exception cref="SqliteException">Thrown when the database cannot be read or the file cannot be written.</exception>
    public static Task SnapshotFileAsync(string databaseFile, string targetFile, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseFile);
        return SnapshotAsync(new SqliteConnectionStringBuilder { DataSource = databaseFile, Pooling = false }.ConnectionString, targetFile, cancellationToken);
    }

    /// <summary>Gets the database file a connection string names.</summary>
    /// <param name="connectionString">A SQLite connection string.</param>
    /// <returns>The file in its <c>Data Source</c>.</returns>
    public static string FileOf(string connectionString) => new SqliteConnectionStringBuilder(connectionString).DataSource;
}
