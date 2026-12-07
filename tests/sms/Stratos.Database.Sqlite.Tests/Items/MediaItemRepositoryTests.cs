// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Items;

/// <summary>Runs the MediaItemRepository contract (DB-05) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class MediaItemRepositoryTests(SqliteTestDatabase database)
    : MediaItemRepositoryContract(database), IClassFixture<SqliteTestDatabase>;
