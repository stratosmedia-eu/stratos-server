// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Database;
using Stratos.Core.Database.Testing.Contracts;
using Stratos.Core.Items.Queries;
using Stratos.Database.Postgres.Items;

namespace Stratos.Database.Postgres.Tests.Items;

/// <summary>Runs recommendation contracts against Postgres.</summary>
/// <param name="database">The database for this class.</param>
public sealed class SimilarItemQueriesTests(PostgresTestDatabase database)
    : SimilarItemQueriesContract(database), IClassFixture<PostgresTestDatabase>
{
    /// <inheritdoc/>
    protected override IItemBrowseQueries CreateQueries(IDbConnectionFactory factory) => new ItemBrowseQueries(factory);
}
