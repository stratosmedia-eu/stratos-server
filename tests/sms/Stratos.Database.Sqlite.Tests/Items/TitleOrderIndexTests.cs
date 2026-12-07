// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Database.Sqlite.Items;

namespace Stratos.Database.Sqlite.Tests.Items;

/// <summary>Checks that SQLite reads a library page from the title-order index of migration 0008 (DB-07).</summary>
/// <param name="database">The database of this test class.</param>
public sealed class TitleOrderIndexTests(SqliteTestDatabase database) : IClassFixture<SqliteTestDatabase>
{
    /// <summary>
    /// Verifies that the plan of the library page statement walks the index in order: it names the index and
    /// has no sorting step of its own.
    /// </summary>
    [Fact]
    public async Task ListByLibrarySql_QueryPlan_ReadsTheTitleOrderIndexWithoutSorting()
    {
        // Arrange
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var connection = await database.OpenConnectionAsync(cancellationToken);

        // Act
        var plan = (await connection.QueryAsync<(int Id, int Parent, int NotUsed, string Detail)>(new CommandDefinition(
                "EXPLAIN QUERY PLAN " + MediaItemQueries.ListByLibrarySql,
                new { LibraryId = Guid.CreateVersion7(), ProfileId = Guid.CreateVersion7(), Limit = 20, Offset = 0 },
                cancellationToken: cancellationToken)))
            .Select(step => step.Detail)
            .ToArray();

        // Assert
        plan.Should().Contain(step => step.Contains("USING INDEX media_items_library_sort_title_idx", StringComparison.Ordinal));
        plan.Should().NotContain(step => step.Contains("TEMP B-TREE", StringComparison.Ordinal));
    }
}
