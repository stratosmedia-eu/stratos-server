// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Access;

/// <summary>Runs the anonymous library access contract on Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class AnonymousLibraryAccessTests(SqliteTestDatabase database)
    : AnonymousLibraryAccessContract(database), IClassFixture<SqliteTestDatabase>;
