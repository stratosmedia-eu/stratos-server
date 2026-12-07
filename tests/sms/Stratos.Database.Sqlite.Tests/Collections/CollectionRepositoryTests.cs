// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Collections;

/// <summary>Runs the CollectionRepository contract (COLL-01) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class CollectionRepositoryTests(SqliteTestDatabase database)
    : CollectionRepositoryContract(database), IClassFixture<SqliteTestDatabase>;
