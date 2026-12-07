// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Access;

/// <summary>Runs the visibility contract on PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class VisibilityTests(PostgresTestDatabase database)
    : VisibilityContract(database), IClassFixture<PostgresTestDatabase>;
