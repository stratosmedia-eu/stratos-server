// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using NSubstitute;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.MediaServer.Endpoints;
using Stratos.Sdk;

namespace Stratos.MediaServer.Tests.Items;

/// <summary>The item list path sets <c>userData.inWatchlist</c> on the items the profile has on its list (H7124).</summary>
public sealed class ItemSummaryWatchlistTests
{
    /// <summary>Verifies that only the watched items carry <c>inWatchlist</c>, and that the others keep their user data as it was.</summary>
    [Fact]
    public async Task ToSummariesAsync_WatchedItems_CarryInWatchlist()
    {
        // Arrange
        var listed = Episode(Guid.CreateVersion7(), 1);
        var other = Episode(Guid.CreateVersion7(), 2);
        var images = Substitute.For<IItemImageStore>();
        images.ListAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ItemImage>>([]));

        // Act
        var summaries = await ItemEndpoints.ToSummariesAsync([listed, other], images, TestContext.Current.CancellationToken, new HashSet<Guid> { listed.Id });

        // Assert
        summaries.Single(summary => summary.Id == listed.Id).UserData!.InWatchlist.Should().BeTrue();
        summaries.Single(summary => summary.Id == other.Id).UserData.Should().BeNull("an item not on the list has no user data");
    }

    /// <summary>Verifies that the facets of a whole page are read with one call, and that empty genres are left out (CAPI-16).</summary>
    [Fact]
    public async Task ToSummariesAsync_Facets_AreReadOnceForThePage()
    {
        // Arrange
        var first = Episode(Guid.CreateVersion7(), 1);
        var second = Episode(Guid.CreateVersion7(), 2);
        var profile = Guid.CreateVersion7();
        var images = Substitute.For<IItemImageStore>();
        images.ListAsync(Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>()).Returns(Task.FromResult<IReadOnlyList<ItemImage>>([]));
        var facets = Substitute.For<IItemFacetQueries>();
        facets.GetFacetsAsync(profile, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>())
            .Returns(Task.FromResult<IReadOnlyDictionary<Guid, ItemFacets>>(new Dictionary<Guid, ItemFacets> { [first.Id] = new(["Drama"], "Studio", "PG") }));

        // Act
        var summaries = await ItemEndpoints.ToSummariesAsync([first, second], images, TestContext.Current.CancellationToken, facets: facets, profileId: profile);

        // Assert
        await facets.Received(1).GetFacetsAsync(profile, Arg.Any<IReadOnlyCollection<Guid>>(), Arg.Any<CancellationToken>());
        summaries[0].Genres.Should().Equal("Drama");
        (summaries[0].Studio, summaries[0].OfficialRating).Should().Be(("Studio", "PG"));
        (summaries[1].Genres, summaries[1].Studio, summaries[1].OfficialRating).Should().Be((null, null, null));
    }

    private static BrowseItem Episode(Guid id, int number) => new()
    {
        Id = id,
        LibraryId = Guid.CreateVersion7(),
        MediaType = MediaType.Video,
        Kind = ItemKind.Episode,
        Title = $"Episode {number}",
        SortTitle = $"Episode {number}",
        IndexNumber = number,
        DateAdded = DateTimeOffset.UnixEpoch,
        DateModified = DateTimeOffset.UnixEpoch,
    };
}
