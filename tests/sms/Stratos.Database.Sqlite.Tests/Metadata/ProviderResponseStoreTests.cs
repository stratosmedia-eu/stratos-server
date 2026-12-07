// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Metadata;

/// <summary>Runs the ProviderResponseStore contract (GAPS #10) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ProviderResponseStoreTests(SqliteTestDatabase database)
    : ProviderResponseStoreContract(database), IClassFixture<SqliteTestDatabase>;
