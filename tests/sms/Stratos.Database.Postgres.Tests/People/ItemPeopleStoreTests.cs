// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.People;

/// <summary>Runs the ItemPeopleStore contract (VID-07) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ItemPeopleStoreTests(PostgresTestDatabase database)
    : ItemPeopleStoreContract(database), IClassFixture<PostgresTestDatabase>;
