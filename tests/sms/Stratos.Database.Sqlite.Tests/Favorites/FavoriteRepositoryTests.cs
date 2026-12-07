// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Favorites;

/// <summary>Runs the FavoriteRepository contract (GAPS #92) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class FavoriteRepositoryTests(SqliteTestDatabase database)
    : FavoriteRepositoryContract(database), IClassFixture<SqliteTestDatabase>;
