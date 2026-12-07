// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.SecondFactors;

/// <summary>Runs the SecondFactorStore contract (2FA-01) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class SecondFactorStoreTests(SqliteTestDatabase database)
    : SecondFactorStoreContract(database), IClassFixture<SqliteTestDatabase>;
