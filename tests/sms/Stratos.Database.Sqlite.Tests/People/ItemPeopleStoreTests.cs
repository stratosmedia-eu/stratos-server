// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.People;

/// <summary>Runs the ItemPeopleStore contract (VID-07) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ItemPeopleStoreTests(SqliteTestDatabase database)
    : ItemPeopleStoreContract(database), IClassFixture<SqliteTestDatabase>;
