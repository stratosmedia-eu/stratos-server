// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Scanning;

/// <summary>Runs the scan store contract (LIB-03) against the PostgreSQL provider.</summary>
/// <param name="database">The migrated database of this class.</param>
public sealed class ScanStoreTests(PostgresTestDatabase database)
    : ScanStoreContract(database), IClassFixture<PostgresTestDatabase>;
