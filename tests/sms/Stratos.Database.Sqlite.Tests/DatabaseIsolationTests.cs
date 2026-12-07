// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests;

/// <summary>Writes into its own database; <see cref="DatabaseIsolationOtherTests"/> does the same in parallel.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class DatabaseIsolationTests(SqliteTestDatabase database)
    : DatabaseIsolationContract(database), IClassFixture<SqliteTestDatabase>;

/// <summary>Writes into its own database; <see cref="DatabaseIsolationTests"/> does the same in parallel.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class DatabaseIsolationOtherTests(SqliteTestDatabase database)
    : DatabaseIsolationContract(database), IClassFixture<SqliteTestDatabase>;
