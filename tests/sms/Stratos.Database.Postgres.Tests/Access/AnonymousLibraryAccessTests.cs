// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Access;

/// <summary>Runs the anonymous library access contract on Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AnonymousLibraryAccessTests(PostgresTestDatabase database)
    : AnonymousLibraryAccessContract(database), IClassFixture<PostgresTestDatabase>;
