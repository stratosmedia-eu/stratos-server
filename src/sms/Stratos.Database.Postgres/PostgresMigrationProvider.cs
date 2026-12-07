// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using DbUp;
using DbUp.Builder;
using Stratos.Core.Database.Migrations;

namespace Stratos.Database.Postgres;

/// <summary>Points the migration runner at the PostgreSQL scripts embedded in this assembly.</summary>
internal sealed class PostgresMigrationProvider : IMigrationProvider
{
    private const string Schema = "public";

    /// <inheritdoc/>
    public string Name => PostgresDatabase.ProviderName;

    /// <inheritdoc/>
    public MigrationSource Core { get; } =
        MigrationSource.ForCore(typeof(PostgresMigrationProvider).Assembly, "Stratos.Database.Postgres.migrations.");

    /// <inheritdoc/>
    public UpgradeEngineBuilder CreateEngineBuilder(string connectionString, string journalTable) =>
        DeployChanges.To.PostgresqlDatabase(connectionString).JournalToPostgresqlTable(Schema, journalTable);
}
