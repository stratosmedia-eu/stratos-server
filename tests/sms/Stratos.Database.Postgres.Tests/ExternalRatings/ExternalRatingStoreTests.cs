// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.ExternalRatings;

/// <summary>Runs the ExternalRatingStore contract (VID-08.3a) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ExternalRatingStoreTests(PostgresTestDatabase database)
    : ExternalRatingStoreContract(database), IClassFixture<PostgresTestDatabase>;
