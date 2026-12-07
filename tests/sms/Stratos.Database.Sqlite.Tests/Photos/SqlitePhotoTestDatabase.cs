// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Photos;

namespace Stratos.Database.Sqlite.Tests.Photos;

/// <summary>A class fixture: one migrated SQLite database with the photos plugin's tables for all tests of one test class.</summary>
/// <param name="fixture">The SQLite fixture shared by the test assembly.</param>
public sealed class SqlitePhotoTestDatabase(SqliteFixture fixture) : PhotoTestDatabase(fixture);
