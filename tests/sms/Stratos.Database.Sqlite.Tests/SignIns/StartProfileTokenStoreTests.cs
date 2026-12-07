// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.SignIns;

/// <summary>Runs the start-token store contract on SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class StartProfileTokenStoreTests(SqliteTestDatabase database)
    : StartProfileTokenStoreContract(database), IClassFixture<SqliteTestDatabase>;
