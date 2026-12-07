// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Data.Sqlite;

namespace Stratos.Database.Sqlite;

/// <summary>
/// Creates the provider's connections. Every connection to a Stratos SQLite database comes from here,
/// the migration runner's included, so each one enforces foreign keys and knows <see cref="SqliteText"/>.
/// </summary>
internal static class SqliteConnections
{
    /// <summary>
    /// How long a statement waits for another connection's write lock before it fails, in seconds, unless
    /// the connection string sets <c>Default Timeout</c> itself.
    /// </summary>
    public const int BusyTimeoutSeconds = 30;

    private const string DefaultTimeoutKeyword = "Default Timeout";

    /// <summary>Opens a connection, ready for queries.</summary>
    /// <param name="connectionString">The configured connection string.</param>
    /// <param name="pooled">
    /// <c>false</c> to open the file anew instead of reusing a pooled connection, which may still hold the
    /// schema as it was when that connection last looked.
    /// </param>
    /// <returns>The open connection.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="connectionString"/> is not a SQLite connection string.</exception>
    /// <exception cref="SqliteException">Thrown when the database file cannot be opened.</exception>
    public static SqliteConnection Open(string connectionString, bool pooled = true)
    {
        var connection = Create(connectionString, pooled);
        try
        {
            connection.Open();
            SetUp(connection);
            return connection;
        }
        catch
        {
            connection.Dispose();
            throw;
        }
    }

    /// <summary>Opens a connection, ready for queries.</summary>
    /// <param name="connectionString">The configured connection string.</param>
    /// <param name="cancellationToken">Token to cancel the operation.</param>
    /// <returns>The open connection.</returns>
    /// <exception cref="ArgumentException">Thrown when <paramref name="connectionString"/> is not a SQLite connection string.</exception>
    /// <exception cref="SqliteException">Thrown when the database file cannot be opened.</exception>
    /// <exception cref="OperationCanceledException">Thrown when <paramref name="cancellationToken"/> is canceled.</exception>
    public static async Task<SqliteConnection> OpenAsync(string connectionString, CancellationToken cancellationToken)
    {
        var connection = Create(connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken).ConfigureAwait(false);
            SetUp(connection);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Gets the full path of the database file a connection string names.</summary>
    /// <param name="connectionString">The configured connection string.</param>
    /// <returns>The path, or <c>null</c> for an in-memory database or a <c>file:</c> URI.</returns>
    public static string? GetFilePath(string connectionString)
    {
        var builder = new SqliteConnectionStringBuilder(connectionString);
        var dataSource = builder.DataSource;
        return builder.Mode == SqliteOpenMode.Memory
            || string.IsNullOrEmpty(dataSource)
            || dataSource.StartsWith(':')
            || dataSource.StartsWith("file:", StringComparison.OrdinalIgnoreCase)
                ? null
                : Path.GetFullPath(dataSource);
    }

    /// <summary>Creates the folder of the database file, because SQLite creates the file but not its folder.</summary>
    /// <param name="connectionString">The configured connection string.</param>
    public static void EnsureDirectory(string connectionString)
    {
        if (GetFilePath(connectionString) is { } path && Path.GetDirectoryName(path) is { Length: > 0 } directory)
        {
            Directory.CreateDirectory(directory);
        }
    }

    private static SqliteConnection Create(string connectionString, bool pooled = true)
    {
        // SQLite does not enforce foreign keys unless each connection asks for it.
        var builder = new SqliteConnectionStringBuilder(connectionString) { ForeignKeys = true };
        if (!pooled)
        {
            builder.Pooling = false;
        }

        if (!builder.ShouldSerialize(DefaultTimeoutKeyword))
        {
            builder.DefaultTimeout = BusyTimeoutSeconds;
        }

        return new SqliteConnection(builder.ConnectionString);
    }

    private static void SetUp(SqliteConnection connection)
    {
        // After Open, not before: the driver forgets that a function is deterministic when it registers
        // it during Open, and SQLite then refuses the function in an index.
        SqliteText.Register(connection);

        // With the write-ahead log, NORMAL cannot corrupt the file; a power cut can only lose the last
        // commits. FULL would sync the disk on every progress update.
        using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA synchronous = NORMAL";
        command.ExecuteNonQuery();
    }
}
