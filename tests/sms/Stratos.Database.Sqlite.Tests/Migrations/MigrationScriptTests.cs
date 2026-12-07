// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Migrations;

/// <summary>Checks the SQLite migration scripts against the migration rules.</summary>
/// <param name="sqlite">The fixture shared by the test assembly.</param>
public sealed class MigrationScriptTests(SqliteFixture sqlite) : MigrationScriptContract(sqlite);
