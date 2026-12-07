// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts.Comics;

namespace Stratos.Database.Postgres.Tests.Comics;

/// <summary>Runs the comic store contract (CMX-01) against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ComicStoreTests(PostgresComicTestDatabase database)
    : ComicStoreContract(database), IClassFixture<PostgresComicTestDatabase>;
