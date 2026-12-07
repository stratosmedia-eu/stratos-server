// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Jobs;

/// <summary>Runs the AnalysisBackfillStore contract (GAPS #58) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AnalysisBackfillStoreTests(SqliteTestDatabase database)
    : AnalysisBackfillStoreContract(database), IClassFixture<SqliteTestDatabase>;
