// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.ExternalRatings;

/// <summary>Runs the ExternalRatingStore contract (VID-08.3a) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ExternalRatingStoreTests(SqliteTestDatabase database)
    : ExternalRatingStoreContract(database), IClassFixture<SqliteTestDatabase>;
