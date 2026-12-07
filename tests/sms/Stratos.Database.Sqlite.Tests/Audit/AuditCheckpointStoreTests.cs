// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Audit;

/// <summary>Runs the AuditCheckpointStore contract (AUD-02) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AuditCheckpointStoreTests(SqliteTestDatabase database)
    : AuditCheckpointStoreContract(database), IClassFixture<SqliteTestDatabase>;
