// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.ProfileRatings;

/// <summary>Runs the ProfileRatingRepository contract (VID-08.5a) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ProfileRatingRepositoryTests(PostgresTestDatabase database)
    : ProfileRatingRepositoryContract(database), IClassFixture<PostgresTestDatabase>;
