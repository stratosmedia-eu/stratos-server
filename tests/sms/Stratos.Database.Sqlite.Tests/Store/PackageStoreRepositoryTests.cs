// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Sqlite.Tests.Store;

/// <summary>Runs the PackageStoreRepository contract (ORB-03) against Sqlite.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class PackageStoreRepositoryTests(SqliteTestDatabase database)
    : PackageStoreRepositoryContract(database), IClassFixture<SqliteTestDatabase>;
