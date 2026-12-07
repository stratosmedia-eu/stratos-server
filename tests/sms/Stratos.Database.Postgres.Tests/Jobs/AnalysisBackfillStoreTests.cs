// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Jobs;

/// <summary>Runs the AnalysisBackfillStore contract (GAPS #58) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AnalysisBackfillStoreTests(PostgresTestDatabase database)
    : AnalysisBackfillStoreContract(database), IClassFixture<PostgresTestDatabase>;
