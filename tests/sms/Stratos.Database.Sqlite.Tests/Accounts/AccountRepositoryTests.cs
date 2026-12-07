// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Accounts;

/// <summary>Runs the AccountRepository contract (DB-05) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AccountRepositoryTests(SqliteTestDatabase database)
    : AccountRepositoryContract(database), IClassFixture<SqliteTestDatabase>;
