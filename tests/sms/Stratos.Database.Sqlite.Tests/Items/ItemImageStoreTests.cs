// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Items;

/// <summary>Runs the ItemImageStore contract (VID-04.2) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ItemImageStoreTests(SqliteTestDatabase database)
    : ItemImageStoreContract(database), IClassFixture<SqliteTestDatabase>;
