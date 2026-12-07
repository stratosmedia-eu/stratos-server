// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Collections;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Plugin.Comics.Data;
using Stratos.Plugin.Comics.Model;
using Stratos.Sdk;

namespace Stratos.Core.Database.Testing.Contracts.Comics;

/// <summary>The behavior <see cref="IComicStore"/> must have on every database provider (CMX-01).</summary>
/// <param name="database">The database of the deriving test class, with the comics tables.</param>
public abstract class ComicStoreContract(ComicTestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that an issue's details, credits, and pages in order round-trip, and saving again replaces them.</summary>
    [Fact]
    public async Task SaveIssueAsync_FullDetails_RoundTripsAndReplaces()
    {
        // Arrange
        var store = await database.GetComicStoreAsync(Cancel);
        var library = TestDataFactory.CreateLibrary(mediaType: MediaType.Comic);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        var series = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.ComicSeries, "One Piece", _added).Value;
        var item = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.ComicIssue, "Romance Dawn", _added, series.Id).Value;
        var items = await GetAsync<IMediaItemRepository>();
        (await items.AddAsync(series, Cancel)).IsSuccess.Should().BeTrue();
        (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        var issue = new ComicDetails(item.Id, library.Id, ComicFormat.Cbz)
        {
            SeriesName = "One Piece",
            SeriesGroup = "Epic Saga",
            StoryArc = "Romance Dawn",
            Number = "1",
            Volume = 1,
            Summary = "A boy sets sail.",
            Publisher = "Shueisha",
            PublishedDate = "1997-12-24",
            Language = "ja",
            IsManga = true,
            Direction = ReadingDirection.Rtl,
            AgeRating = "Teen",
            Credits = [new ComicCredit("writer", "Eiichiro Oda"), new ComicCredit("coverArtist", "Eiichiro Oda")],
            Pages =
            [
                new ComicPage("001.png", 1234) { Type = PageType.FrontCover, Width = 1200, Height = 1800 },
                new ComicPage("002.png", 2345) { IsDoublePage = true },
                new ComicPage("003.png", 3456) { Type = PageType.BackCover },
            ],
        };

        // Act
        await store.SaveIssueAsync(issue, Cancel);
        var stored = await store.GetIssueAsync(item.Id, Cancel);
        await store.SaveIssueAsync(issue with { Pages = [new ComicPage("only.png", 1)], Credits = [] }, Cancel);
        var replaced = await store.GetIssueAsync(item.Id, Cancel);
        (await items.DeleteAsync(item.Id, Cancel)).Should().BeTrue();

        // Assert
        stored.Should().BeEquivalentTo(issue);
        stored.Should().BeOfType<ComicDetails>().Which.Pages.Select(page => page.EntryName).Should().Equal("001.png", "002.png", "003.png");
        replaced.Should().BeOfType<ComicDetails>().Which.Pages.Should().ContainSingle();
        (await store.GetIssueAsync(item.Id, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies ComicInfo collection tags are grouped separately by source, normalized names, and library.</summary>
    [Fact]
    public async Task ListCollectionGroupsAsync_ComicInfoTags_GroupsBySourceAndLibrary()
    {
        var store = await database.GetComicStoreAsync(Cancel);
        var library = TestDataFactory.CreateLibrary(mediaType: MediaType.Comic);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        var otherLibrary = TestDataFactory.CreateLibrary(mediaType: MediaType.Comic);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(otherLibrary, Cancel)).IsSuccess.Should().BeTrue();
        var items = await GetAsync<IMediaItemRepository>();
        var first = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.ComicIssue, "Issue 1", _added).Value;
        var second = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.ComicIssue, "Issue 2", _added).Value;
        var elsewhere = MediaItem.Create(Guid.CreateVersion7(), otherLibrary.Id, ItemKind.ComicIssue, "Other", _added).Value;
        foreach (var item in new[] { first, second, elsewhere })
        {
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        }

        await store.SaveIssueAsync(new ComicDetails(first.Id, library.Id, ComicFormat.Cbz) { StoryArc = "Civil War", SeriesGroup = "Avengers" }, Cancel);
        await store.SaveIssueAsync(new ComicDetails(second.Id, library.Id, ComicFormat.Cbz) { StoryArc = "Civil War", SeriesGroup = "Ultimates" }, Cancel);
        await store.SaveIssueAsync(new ComicDetails(elsewhere.Id, otherLibrary.Id, ComicFormat.Cbz) { StoryArc = "Civil War", SeriesGroup = "Avengers" }, Cancel);

        var arcs = await store.ListCollectionGroupsAsync(library.Id, CollectionSource.ComicStoryArc, Cancel);
        var series = await store.ListCollectionGroupsAsync(library.Id, CollectionSource.ComicSeriesGroup, Cancel);
        arcs.Should().ContainSingle().Which.Should().BeEquivalentTo(new CollectionGroup("Civil War", [first.Id, second.Id]));
        series.Select(group => group.Key).Should().Equal("Avengers", "Ultimates");
        series.SelectMany(group => group.ItemIds).Should().BeEquivalentTo(new[] { first.Id, second.Id });
    }

    /// <summary>Verifies page progress is profile-scoped, upserted, and omitted from continue reading when complete.</summary>
    [Fact]
    public async Task ReadingProgressAsync_IsProfileScopedAndCompletesAtLastPage()
    {
        var store = await database.GetComicStoreAsync(Cancel);
        var library = TestDataFactory.CreateLibrary(mediaType: MediaType.Comic);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        var item = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.ComicIssue, "Issue", _added).Value;
        var items = await GetAsync<IMediaItemRepository>();
        (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        var account = await SeedAccountAsync();
        var profileId = account.Profiles[0].Id;
        var otherProfile = (await SeedAccountAsync()).Profiles[0].Id;
        var first = new ComicReadingProgress(profileId, item.Id, 2, 5, _added.AddMinutes(1));

        await store.SaveReadingProgressAsync(first, Cancel);
        (await store.GetReadingProgressAsync(profileId, item.Id, Cancel)).Should().Be(first);
        (await store.GetReadingProgressAsync(otherProfile, item.Id, Cancel)).Should().BeNull();

        var later = first with { Page = 4, UpdatedAt = _added.AddMinutes(2) };
        await store.SaveReadingProgressAsync(later, Cancel);
        (await store.GetReadingProgressAsync(profileId, item.Id, Cancel)).Should().Be(later);
        (await store.ListContinueReadingAsync(profileId, 10, Cancel)).Should().ContainSingle().Which.Should().Be(later);
        await store.SaveReadingProgressAsync(later with { Page = 5, UpdatedAt = _added.AddMinutes(3) }, Cancel);
        (await store.ListContinueReadingAsync(profileId, 10, Cancel)).Should().BeEmpty();

        (await items.DeleteAsync(item.Id, Cancel)).Should().BeTrue();
        (await store.GetReadingProgressAsync(profileId, item.Id, Cancel)).Should().BeNull();
    }
}
