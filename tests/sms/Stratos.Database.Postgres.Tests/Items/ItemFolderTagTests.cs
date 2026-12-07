// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Items;

/// <summary>Runs the folder tag contract (ORG-02) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ItemFolderTagTests(PostgresTestDatabase database)
    : ItemFolderTagContract(database), IClassFixture<PostgresTestDatabase>;
