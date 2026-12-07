// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing;

namespace Stratos.Database.Sqlite.Tests;

/// <summary>A class fixture: one migrated SQLite database file for all tests of one test class.</summary>
/// <param name="sqlite">The fixture shared by the test assembly.</param>
public sealed class SqliteTestDatabase(SqliteFixture sqlite) : TestDatabase(sqlite);
