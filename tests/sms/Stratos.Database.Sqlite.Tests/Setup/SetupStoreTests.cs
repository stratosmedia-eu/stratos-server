// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Setup;

/// <summary>Runs the setup store contract on SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class SetupStoreTests(SqliteTestDatabase database)
    : SetupStoreContract(database), IClassFixture<SqliteTestDatabase>;
