// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.ProfileRatings;

/// <summary>Runs the ProfileRatingRepository contract (VID-08.5a) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ProfileRatingRepositoryTests(SqliteTestDatabase database)
    : ProfileRatingRepositoryContract(database), IClassFixture<SqliteTestDatabase>;
