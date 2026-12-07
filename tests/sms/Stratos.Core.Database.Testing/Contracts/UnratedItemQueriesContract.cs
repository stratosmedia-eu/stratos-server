// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Items.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Paging;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>The behavior <see cref="IUnratedItemQueries"/> must have on every database provider (PROF-05.3).</summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class UnratedItemQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    /// <summary>Verifies paging includes unrated items and unknown ratings, but excludes items with a usable age.</summary>
    [Fact]
    public async Task ListAsync_UnratedAndUnknownAgeItems_ReturnsOrderedPages()
    {
        var queries = await GetAsync<IUnratedItemQueries>();
        var library = await SeedLibraryAsync();
        var noRating = await SeedItemAsync(library.Id, title: "Alpha without rating");
        var unknownAge = await SeedItemAsync(library.Id, title: "Beta unknown rating", withRating: true);
        var rated = await SeedItemAsync(library.Id, title: "Gamma rated", withRating: true);
        await using (var connection = await OpenConnectionAsync())
        {
            await connection.ExecuteAsync(
                "UPDATE media_item_ratings SET min_age = NULL WHERE media_item_id = @Id",
                new { Id = unknownAge.Id });
        }

        var first = await queries.ListAsync(new PageRequest(1, 1), Cancel);
        var second = await queries.ListAsync(new PageRequest(2, 1), Cancel);

        first.Items.Select(item => item.Id).Should().Equal(noRating.Id);
        second.Items.Select(item => item.Id).Should().Equal(unknownAge.Id);
        first.Items.Concat(second.Items).Select(item => item.Id).Should().NotContain(rated.Id);
        (first.TotalItems, first.TotalPages, second.TotalItems).Should().Be((2, 2, 2));
        first.Items[0].Title.Should().Be("Alpha without rating");
        first.Items[0].LibraryId.Should().Be(library.Id);
        first.Items[0].Kind.Should().Be(ItemKind.Movie);
        first.Items[0].MediaType.Should().Be(MediaType.Video);
    }
}
