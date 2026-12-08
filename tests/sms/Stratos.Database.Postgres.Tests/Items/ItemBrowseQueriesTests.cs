// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database;
using Stratos.Core.Database.Testing.Contracts;
using Stratos.Core.Items.Queries;
using Stratos.Database.Postgres.Items;

namespace Stratos.Database.Postgres.Tests.Items;

/// <summary>Runs the ItemBrowseQueries contract against PostgreSQL.</summary>
/// <param name="database">The database of this test class.</param>
public sealed class ItemBrowseQueriesTests(PostgresTestDatabase database)
    : ItemBrowseQueriesContract(database), IClassFixture<PostgresTestDatabase>
{
    /// <inheritdoc/>
    protected override IItemBrowseQueries CreateQueries(IDbConnectionFactory factory) => new ItemBrowseQueries(factory);
}
