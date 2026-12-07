// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Libraries;

/// <summary>Runs the LibraryRepository contract (DB-05) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class LibraryRepositoryTests(PostgresTestDatabase database)
    : LibraryRepositoryContract(database), IClassFixture<PostgresTestDatabase>;
