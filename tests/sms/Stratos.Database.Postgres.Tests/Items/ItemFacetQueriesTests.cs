// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database.Testing.Contracts;

namespace Stratos.Database.Postgres.Tests.Items;

/// <summary>Runs the item facet queries contract (CAPI-16) against Postgres.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ItemFacetQueriesTests(PostgresTestDatabase database)
    : ItemFacetQueriesContract(database), IClassFixture<PostgresTestDatabase>;
