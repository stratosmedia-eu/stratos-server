// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.SignIns;

/// <summary>Runs the sign-in store contract on SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class SignInStoreTests(SqliteTestDatabase database)
    : SignInStoreContract(database), IClassFixture<SqliteTestDatabase>;
