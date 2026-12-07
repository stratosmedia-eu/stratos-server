// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Migrations;

/// <summary>Checks the PostgreSQL migration scripts against the migration rules.</summary>
/// <param name="postgres">The PostgreSQL server shared by the test assembly; the scripts are read from the provider, not from it.</param>
public sealed class MigrationScriptTests(PostgresFixture postgres) : MigrationScriptContract(postgres);
