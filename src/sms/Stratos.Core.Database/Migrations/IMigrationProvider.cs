// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using DbUp.Builder;

namespace Stratos.Core.Database.Migrations;

/// <summary>
/// What a database provider contributes to the migration runner: where its own scripts are and how to
/// reach its database. Everything else (ordering, transactions, plugins) is the runner's.
/// </summary>
public interface IMigrationProvider
{
    /// <summary>Gets the provider's configuration name, the value of <c>Database:Provider</c>.</summary>
    string Name { get; }

    /// <summary>Gets the server's own migrations, embedded in the provider assembly.</summary>
    MigrationSource Core { get; }

    /// <summary>
    /// Creates a DbUp engine builder bound to the provider's database and the given journal table.
    /// The runner adds the scripts and the transaction setting.
    /// </summary>
    /// <param name="connectionString">The connection string of the database to migrate.</param>
    /// <param name="journalTable">The table that records the applied scripts.</param>
    /// <returns>The builder.</returns>
    UpgradeEngineBuilder CreateEngineBuilder(string connectionString, string journalTable);
}
