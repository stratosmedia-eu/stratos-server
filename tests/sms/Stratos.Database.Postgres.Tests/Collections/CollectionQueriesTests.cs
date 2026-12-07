// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Collections;

/// <summary>Runs the CollectionQueries contract (COLL-01) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class CollectionQueriesTests(PostgresTestDatabase database)
    : CollectionQueriesContract(database), IClassFixture<PostgresTestDatabase>;
