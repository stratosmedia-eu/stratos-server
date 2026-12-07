// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.SignIns;

/// <summary>Runs the sign-in store contract on PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class SignInStoreTests(PostgresTestDatabase database)
    : SignInStoreContract(database), IClassFixture<PostgresTestDatabase>;
