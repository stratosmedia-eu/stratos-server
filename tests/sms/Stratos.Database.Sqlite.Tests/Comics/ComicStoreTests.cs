// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Comics;

namespace Stratos.Database.Sqlite.Tests.Comics;

/// <summary>Runs the comic store contract (CMX-01) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ComicStoreTests(SqliteComicTestDatabase database)
    : ComicStoreContract(database), IClassFixture<SqliteComicTestDatabase>;
