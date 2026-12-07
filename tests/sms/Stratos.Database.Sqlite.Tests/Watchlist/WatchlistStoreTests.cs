// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Watchlist;

/// <summary>Runs the WatchlistStore contract (PROG-06) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class WatchlistStoreTests(SqliteTestDatabase database)
    : WatchlistStoreContract(database), IClassFixture<SqliteTestDatabase>;
