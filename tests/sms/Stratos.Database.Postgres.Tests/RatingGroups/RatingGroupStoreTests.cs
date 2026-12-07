// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.RatingGroups;

/// <summary>Runs the RatingGroupStore contract (PROF-02) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class RatingGroupStoreTests(PostgresTestDatabase database)
    : RatingGroupStoreContract(database), IClassFixture<PostgresTestDatabase>;
