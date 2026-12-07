// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Database.Postgres.Items;

namespace Stratos.Database.Postgres.Tests.Items;

/// <summary>Checks that PostgreSQL can read a library page from the title-order index of migration 0008 (DB-07).</summary>
/// <param name="database">The database of this test class.</param>
public sealed class TitleOrderIndexTests(PostgresTestDatabase database) : IClassFixture<PostgresTestDatabase>
{
    /// <summary>
    /// Verifies that the plan of the library page statement walks the index in order: it names the index and
    /// has no sorting step of its own.
    /// </summary>
    /// <remarks>
    /// On the empty tables of a test the planner would rather scan the table, so the cheaper choices are
    /// switched off for this transaction. An index in another collation would still show a Sort step
    /// (switching sorting off only makes it expensive), which is what this test is for.
    /// </remarks>
    [Fact]
    public async Task ListByLibrarySql_QueryPlan_ReadsTheTitleOrderIndexWithoutSorting()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken);
        await connection.ExecuteAsync(new CommandDefinition(
            "SET LOCAL enable_seqscan = off; SET LOCAL enable_bitmapscan = off; SET LOCAL enable_sort = off",
            transaction: transaction,
            cancellationToken: cancellationToken));

        // Act
        var plan = string.Join('\n', await connection.QueryAsync<string>(new CommandDefinition(
            "EXPLAIN " + MediaItemQueries.ListByLibrarySql,
            new { LibraryId = Guid.CreateVersion7(), ProfileId = Guid.CreateVersion7(), Limit = 20, Offset = 0 },
            transaction,
            cancellationToken: cancellationToken)));

        // Assert
        plan.Should().Contain("Index Scan using media_items_library_sort_title_idx");
        plan.Should().NotContain("Sort");
    }
}
