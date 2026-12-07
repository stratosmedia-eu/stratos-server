// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.People;

/// <summary>Runs the PersonStore contract (VID-08.2c) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class PersonStoreTests(PostgresTestDatabase database)
    : PersonStoreContract(database), IClassFixture<PostgresTestDatabase>;
