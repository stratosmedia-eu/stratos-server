// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Photos;

namespace Stratos.Database.Sqlite.Tests.Photos;

/// <summary>Runs the photo store and queries contract (PHOTO-01) against SQLite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class PhotoStoreTests(SqlitePhotoTestDatabase database)
    : PhotoStoreContract(database), IClassFixture<SqlitePhotoTestDatabase>;
