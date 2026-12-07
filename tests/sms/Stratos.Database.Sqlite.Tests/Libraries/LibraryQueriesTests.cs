// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Libraries;

/// <summary>Runs the LibraryQueries contract (DB-05) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class LibraryQueriesTests(SqliteTestDatabase database)
    : LibraryQueriesContract(database), IClassFixture<SqliteTestDatabase>;
