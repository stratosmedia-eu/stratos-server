// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Store;

/// <summary>Runs the PackageStoreRepository contract (ORB-03) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class PackageStoreRepositoryTests(PostgresTestDatabase database)
    : PackageStoreRepositoryContract(database), IClassFixture<PostgresTestDatabase>;
