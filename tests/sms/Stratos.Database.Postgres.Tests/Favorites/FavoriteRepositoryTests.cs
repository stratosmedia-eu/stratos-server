// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Favorites;

/// <summary>Runs the FavoriteRepository contract (GAPS #92) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class FavoriteRepositoryTests(PostgresTestDatabase database)
    : FavoriteRepositoryContract(database), IClassFixture<PostgresTestDatabase>;
