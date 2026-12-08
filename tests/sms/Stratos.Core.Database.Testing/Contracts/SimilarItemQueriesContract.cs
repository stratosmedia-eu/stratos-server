// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Collections;
using Stratos.Core.Items;
using Stratos.Core.Items.Images;
using Stratos.Core.Items.Queries;
using Stratos.Core.Items.Texts;
using Stratos.Core.Libraries;
using Stratos.Core.People;
using Stratos.Sdk;
using Stratos.Sdk.Collections;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>Exercises recommendation ranking, visibility and command count on both database providers.</summary>
/// <param name="database">The database for the deriving test class.</param>
public abstract class SimilarItemQueriesContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 12, 6, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Builds the concrete query over a command-log connection factory.</summary>
    /// <param name="factory">The provider connection factory.</param>
    /// <returns>The provider browse queries.</returns>
    protected abstract IItemBrowseQueries CreateQueries(IDbConnectionFactory factory);

    /// <summary>Verifies overlap scoring and tiebreakers, private collection isolation, visibility and one SQL command with artwork.</summary>
    [Fact]
    public async Task ListSimilarAsync_SharedMetadata_RanksVisibleItemsInOneCommand()
    {
        var visible = await SeedLibraryAsync();
        var hidden = await SeedLibraryAsync();
        var account = await SeedAccountAsync(hasAllLibraries: false);
        var other = await SeedAccountAsync();
        var profile = account.Profiles[0].Id;
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, [visible.Id], Cancel);

        var source = await SeedTitleAsync(visible.Id, "Subject");
        var strongest = await SeedTitleAsync(visible.Id, "Two genres and director");
        var higherRating = await SeedTitleAsync(visible.Id, "Higher rating", year: 2005);
        var newer = await SeedTitleAsync(visible.Id, "Newer", year: 2020);
        var older = await SeedTitleAsync(visible.Id, "Older", year: 2010);
        var inCollection = await SeedTitleAsync(visible.Id, "Shared collection");
        var privateOnly = await SeedTitleAsync(visible.Id, "Private collection");
        var forbidden = await SeedTitleAsync(hidden.Id, "Hidden strong match");
        await StoreTextsAsync(source.Id, 9.0, "Drama", "Mystery");
        await StoreTextsAsync(strongest.Id, 4.0, "drama", "Mystery");
        await StoreTextsAsync(higherRating.Id, 9.0, "Drama");
        await StoreTextsAsync(newer.Id, 7.0, "Drama");
        await StoreTextsAsync(older.Id, 7.0, "Drama");
        await StoreTextsAsync(forbidden.Id, 10.0, "Drama", "Mystery");

        var people = await GetAsync<IItemPeopleStore>();
        foreach (var item in new[] { source, strongest, forbidden })
        {
            await people.ReplaceAsync(item.Id, [new ItemPerson(item.Id, 0, PersonKind.Director, "Shared Director", null, 7301, null, "Director")], Cancel);
        }

        await StoreCollectionAsync(null, "Shared", source.Id, inCollection.Id);
        await StoreCollectionAsync(other.Profiles[0].Id, "Private", source.Id, privateOnly.Id);
        var image = new ItemImage(strongest.Id, ImageType.Primary, 0, ImageSource.Remote, null,
            "https://images.example.test/photo.jpg", "poster", "blur", 300, 450, _added);
        await (await GetAsync<IItemImageStore>()).ReplaceAsync(strongest.Id, [image, image with { Type = ImageType.Backdrop, Tag = "backdrop" }], Cancel);

        var recording = new RecordingDbConnectionFactory(await GetAsync<IDbConnectionFactory>());
        var queries = CreateQueries(recording);
        var ranked = await queries.ListSimilarAsync(source.Id, profile, IItemBrowseQueries.DefaultSimilarLimit, Cancel);
        recording.Statements.Should().ContainSingle();
        var limited = await queries.ListSimilarAsync(source.Id, profile, 1, Cancel);
        recording.Statements.Should().HaveCount(2);
        var hiddenSource = await queries.ListSimilarAsync(forbidden.Id, profile, 1, Cancel);

        Assert.NotNull(ranked);
        Assert.NotNull(limited);
        ranked.Items.Select(item => item.Id).Should().Equal(strongest.Id, higherRating.Id, newer.Id, older.Id, inCollection.Id);
        limited.Items.Select(item => item.Id).Should().Equal(strongest.Id);
        limited.Images.Select(each => each.Tag).Should().Contain("poster").And.Contain("backdrop").And.HaveCount(2);
        hiddenSource.Should().BeNull();
        recording.Statements.Should().HaveCount(3);
        recording.Statements.Should().OnlyContain(statement => statement.StartsWith("WITH subject AS", StringComparison.Ordinal));
    }

    /// <summary>Verifies that actors after the tenth billed actor on either item and non-director crew do not increase similarity.</summary>
    [Fact]
    public async Task ListSimilarAsync_CastAndCrew_UsesTheFirstTenActorsAndDirectors()
    {
        var library = await SeedLibraryAsync();
        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var source = await SeedTitleAsync(library.Id, "Subject");
        var matched = await SeedTitleAsync(library.Id, "Billed match");
        var lateOnSource = await SeedTitleAsync(library.Id, "Actor billed late on subject");
        var lateOnCandidate = await SeedTitleAsync(library.Id, "Actor billed late on candidate");
        var writer = await SeedTitleAsync(library.Id, "Same writer");
        var empty = await SeedTitleAsync(library.Id, "No metadata");

        var people = await GetAsync<IItemPeopleStore>();
        var cast = Enumerable.Range(1, 11).Select(order => Actor(source.Id, order, 1000 + order)).ToList();
        cast.Insert(0, new ItemPerson(source.Id, 0, PersonKind.Writer, "Shared Writer", null, 5050, null, "Writer"));
        await people.ReplaceAsync(source.Id, cast, Cancel);
        await people.ReplaceAsync(matched.Id, [Actor(matched.Id, 0, 1010)], Cancel);
        await people.ReplaceAsync(lateOnSource.Id, [Actor(lateOnSource.Id, 0, 1011)], Cancel);
        await people.ReplaceAsync(lateOnCandidate.Id,
            [.. Enumerable.Range(0, 10).Select(order => Actor(lateOnCandidate.Id, order, 2000 + order)), Actor(lateOnCandidate.Id, 10, 1001)], Cancel);
        await people.ReplaceAsync(writer.Id, [new ItemPerson(writer.Id, 0, PersonKind.Writer, "Shared Writer", null, 5050, null, "Writer")], Cancel);

        var queries = await GetAsync<IItemBrowseQueries>();
        var ranked = await queries.ListSimilarAsync(source.Id, profile, 50, Cancel);
        var noMatches = await queries.ListSimilarAsync(empty.Id, profile, 50, Cancel);

        Assert.NotNull(ranked);
        Assert.NotNull(noMatches);
        ranked.Items.Select(item => item.Id).Should().Equal(matched.Id);
        noMatches.Items.Should().BeEmpty();
    }

    /// <summary>Verifies the same-media-type boundary and removal of episodes belonging to the source series.</summary>
    [Fact]
    public async Task ListSimilarAsync_Series_ExcludesOwnEpisodesAndOtherMediaTypes()
    {
        var video = await SeedLibraryAsync(content: LibraryContent.Series);
        var music = TestDataFactory.CreateLibrary(mediaType: MediaType.Music);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(music, Cancel)).IsSuccess.Should().BeTrue();
        var source = await SeedTitleAsync(video.Id, "Series", ItemKind.Series);
        var season = await SeedTitleAsync(video.Id, "Season", ItemKind.Season, source.Id);
        var ownEpisode = await SeedTitleAsync(video.Id, "Own episode", ItemKind.Episode, season.Id);
        var another = await SeedTitleAsync(video.Id, "Another series", ItemKind.Series);
        var otherEpisode = await SeedTitleAsync(video.Id, "Another episode", ItemKind.Episode, another.Id);
        var track = await SeedTitleAsync(music.Id, "Track", ItemKind.Track);
        foreach (var item in new[] { source, ownEpisode, otherEpisode, track })
        {
            await StoreTextsAsync(item.Id, null, "Series Match Test Genre");
        }

        var profile = (await SeedAccountAsync()).Profiles[0].Id;
        var page = await (await GetAsync<IItemBrowseQueries>()).ListSimilarAsync(source.Id, profile, 12, Cancel);

        Assert.NotNull(page);
        page.Items.Select(item => item.Id).Should().Equal(otherEpisode.Id);
    }

    private static ItemPerson Actor(Guid itemId, int ordinal, long sourceId) =>
        new(itemId, ordinal, PersonKind.Actor, $"Actor {sourceId}", null, sourceId, null);

    private async Task<MediaItem> SeedTitleAsync(Guid libraryId, string title, ItemKind? kind = null, Guid? parentId = null, int? year = null)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, kind ?? ItemKind.Movie, title, _added, parentId, year: year).Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item;
    }

    private async Task StoreTextsAsync(Guid itemId, double? rating, params string[] genres) =>
        await (await GetAsync<IItemTextStore>()).SetAsync(new ItemTexts(itemId, null, null, null, rating, genres, "test", _added), Cancel);

    private async Task StoreCollectionAsync(Guid? profileId, string name, params Guid[] ids)
    {
        var collection = Collection.Create(Guid.CreateVersion7(), profileId, name, null, null, CollectionOrder.Release, null, _added).Value;
        collection.AddItems(ids, null, isAutomatic: false, _added).IsSuccess.Should().BeTrue();
        await (await GetAsync<ICollectionRepository>()).AddAsync(collection, Cancel);
    }
}
