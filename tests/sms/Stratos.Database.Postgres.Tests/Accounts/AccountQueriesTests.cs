// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Accounts;

/// <summary>Runs the account queries contract on PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AccountQueriesTests(PostgresTestDatabase database)
    : AccountQueriesContract(database), IClassFixture<PostgresTestDatabase>;
