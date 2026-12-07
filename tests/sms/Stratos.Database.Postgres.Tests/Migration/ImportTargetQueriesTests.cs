// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Migration;

/// <summary>Runs the ImportTargetQueries contract (MIG-01.2) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ImportTargetQueriesTests(PostgresTestDatabase database)
    : ImportTargetQueriesContract(database), IClassFixture<PostgresTestDatabase>;
