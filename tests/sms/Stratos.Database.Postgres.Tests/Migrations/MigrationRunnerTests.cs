// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Migrations;

/// <summary>Runs the migration-runner contract (DB-02) against PostgreSQL.</summary>
/// <param name="postgres">The PostgreSQL server shared by the test assembly.</param>
public sealed class MigrationRunnerTests(PostgresFixture postgres) : MigrationRunnerContract(postgres);
