// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Audit;

/// <summary>Runs the AuditCheckpointStore contract (AUD-02) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AuditCheckpointStoreTests(PostgresTestDatabase database)
    : AuditCheckpointStoreContract(database), IClassFixture<PostgresTestDatabase>;
