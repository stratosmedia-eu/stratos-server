// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using DbUp.Builder;
using DbUp.Engine.Transactions;
using DbUp.Sqlite;
using Stratos.Core.Database.Migrations;

namespace Stratos.Database.Sqlite;

/// <summary>Points the migration runner at the SQLite scripts embedded in this assembly.</summary>
internal sealed class SqliteMigrationProvider : IMigrationProvider
{
    /// <inheritdoc/>
    public string Name => SqliteDatabase.ProviderName;

    /// <inheritdoc/>
    public MigrationSource Core { get; } =
        MigrationSource.ForCore(typeof(SqliteMigrationProvider).Assembly, "Stratos.Database.Sqlite.migrations.");

    /// <inheritdoc/>
    public UpgradeEngineBuilder CreateEngineBuilder(string connectionString, string journalTable)
    {
        SqliteConnections.EnsureDirectory(connectionString);

        // DbUp's own SQLite set-up opens plain connections. The scripts need the provider's
        // (SqliteText in indexes, foreign keys on), so the engine is put together here.
        var builder = new UpgradeEngineBuilder();
        builder.Configure(configuration => configuration.ConnectionManager = new ConnectionManager(connectionString));
        builder.Configure(configuration => configuration.Journal = new SqliteTableJournal(
            () => configuration.ConnectionManager,
            () => configuration.Log,
            journalTable));
        builder.Configure(configuration => configuration.ScriptExecutor = new SqliteScriptExecutor(
            () => configuration.ConnectionManager,
            () => configuration.Log,
            null,
            () => configuration.VariablesEnabled,
            configuration.ScriptPreprocessors,
            () => configuration.Journal));
        return builder;
    }

    private sealed class ConnectionManager(string connectionString)
        : DatabaseConnectionManager(_ => SqliteConnections.Open(connectionString))
    {
        /// <summary>A script is one command: SQLite runs every statement in it.</summary>
        public override IEnumerable<string> SplitScriptIntoCommands(string scriptContents) => [scriptContents];
    }
}
