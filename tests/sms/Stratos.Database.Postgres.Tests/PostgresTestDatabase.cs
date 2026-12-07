// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing;

namespace Stratos.Database.Postgres.Tests;

/// <summary>A class fixture: one migrated PostgreSQL database for all tests of one test class.</summary>
/// <param name="postgres">The PostgreSQL server shared by the test assembly.</param>
public sealed class PostgresTestDatabase(PostgresFixture postgres) : TestDatabase(postgres);
