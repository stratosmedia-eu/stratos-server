// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Items;
using Stratos.Core.Playback;
using Stratos.Sdk;
using Stratos.Sdk.Playback;

namespace Stratos.Core.Database.Testing.Contracts;

/// <summary>
/// The behavior <see cref="IMediaItemRepository"/> must have on every database provider (DB-05).
/// Each provider's test project derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class.</param>
public abstract class MediaItemRepositoryContract(TestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 10, 12, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that an item nobody stored is not found.</summary>
    [Fact]
    public async Task GetByIdAsync_UnknownId_ReturnsNull()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();

        // Act
        var item = await repository.GetByIdAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        item.Should().BeNull();
    }

    /// <summary>Verifies that a stored item comes back with every field, its external IDs, and its ratings.</summary>
    [Fact]
    public async Task AddAsync_ItemWithRootRatingAndExternalIds_ComesBackFromGetById()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var parent = await SeedItemAsync(library.Id, title: "Series");
        var item = TestDataFactory.CreateMediaItem(library.Id, library.Roots[0].Id, parent.Id, withRating: true, withExternalIds: true);

        // Act
        var result = await repository.AddAsync(item, Cancel);
        var stored = await repository.GetByIdAsync(item.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        stored.Should().BeEquivalentTo(item);
    }

    /// <summary>Verifies that an item without a root and path (a series, a season) round-trips too.</summary>
    [Fact]
    public async Task AddAsync_ItemWithoutRoot_ComesBackWithoutRootAndPath()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = TestDataFactory.CreateMediaItem(library.Id);

        // Act
        await repository.AddAsync(item, Cancel);
        var stored = await repository.GetByIdAsync(item.Id, Cancel);

        // Assert
        stored.Should().BeEquivalentTo(item);
        stored!.RootId.Should().BeNull();
        stored.Path.Should().BeNull();
    }

    /// <summary>Verifies that the scanner can find an item by the path it is stored at.</summary>
    [Fact]
    public async Task GetByPathAsync_KnownPath_ReturnsTheItem()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync(rootCount: 2);
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id, withRating: true);

        // Act
        var found = await repository.GetByPathAsync(library.Roots[0].Id, item.Path!, Cancel);
        var otherRoot = await repository.GetByPathAsync(library.Roots[1].Id, item.Path!, Cancel);

        // Assert
        found.Should().BeEquivalentTo(item);
        otherRoot.Should().BeNull();
    }

    /// <summary>Verifies that two items cannot lie at the same path of one root, and that the second add stores nothing.</summary>
    [Fact]
    public async Task AddAsync_PathAlreadyTaken_ReturnsPathTakenAndStoresNothing()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var first = await SeedItemAsync(library.Id, library.Roots[0].Id);
        var second = MediaItem.Create(
            Guid.CreateVersion7(), library.Id, ItemKind.Movie, "Copy", _added, rootId: library.Roots[0].Id, path: first.Path, ratings: [TestDataFactory.CreateContentRating()]).Value;

        // Act
        var result = await repository.AddAsync(second, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(MediaItemErrors.PathTaken);
        (await repository.GetByIdAsync(second.Id, Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that an update replaces the item's fields and swaps its ratings for the new ones.</summary>
    [Fact]
    public async Task UpdateAsync_ChangedItem_ReplacesFieldsAndRatings()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id, withRating: true);
        var changed = MediaItem.Create(
            item.Id,
            item.LibraryId,
            ItemKind.Series,
            "Renamed",
            item.DateAdded,
            sortTitle: "Renamed, The",
            year: 1999,
            rootId: item.RootId,
            path: item.Path,
            durationMs: 5_400_000,
            externalIds: ExternalIds.Create(new Dictionary<string, string> { ["tvdb"] = "81189" }).Value,
            ratings: [ContentRating.Create("DE", "FSK 16", 16).Value, ContentRating.Create("US", "TV-MA", null).Value],
            dateModified: item.DateModified.AddHours(1)).Value;

        // Act
        var result = await repository.UpdateAsync(changed, Cancel);
        var stored = await repository.GetByIdAsync(item.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        stored.Should().BeEquivalentTo(changed, options => options.WithoutStrictOrdering());
    }

    /// <summary>Verifies that updating an item nobody stored reports it as missing.</summary>
    [Fact]
    public async Task UpdateAsync_UnknownItem_ReturnsNotFound()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = TestDataFactory.CreateMediaItem(library.Id);

        // Act
        var result = await repository.UpdateAsync(item, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(MediaItemErrors.NotFound(item.Id));
    }

    /// <summary>Verifies that moving an item to the path of another item fails and leaves both as they were.</summary>
    [Fact]
    public async Task UpdateAsync_PathOfAnotherItem_ReturnsPathTakenAndChangesNothing()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var other = await SeedItemAsync(library.Id, library.Roots[0].Id);
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id, withRating: true);
        var moved = MediaItem.Create(
            item.Id, item.LibraryId, item.Kind, item.Title, item.DateAdded, rootId: other.RootId, path: other.Path).Value;

        // Act
        var result = await repository.UpdateAsync(moved, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(MediaItemErrors.PathTaken);
        (await repository.GetByIdAsync(item.Id, Cancel)).Should().BeEquivalentTo(item);
    }

    /// <summary>Verifies that the index number and the end of a range round-trip, and that an item without them gets none back.</summary>
    [Fact]
    public async Task AddAsync_ItemWithIndexNumbers_ComesBackWithThem()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var parent = await SeedItemAsync(library.Id, title: "Season 1");
        var ranged = await AddEpisodeAsync(repository, library.Id, parent.Id, "ranged", 1, 2);
        var plain = await SeedItemAsync(library.Id, parentId: parent.Id);

        // Act
        var storedRanged = await repository.GetByIdAsync(ranged.Id, Cancel);
        var storedPlain = await repository.GetByIdAsync(plain.Id, Cancel);

        // Assert
        storedRanged!.IndexNumber.Should().Be(1);
        storedRanged.IndexNumberEnd.Should().Be(2);
        storedPlain!.IndexNumber.Should().BeNull();
        storedPlain.IndexNumberEnd.Should().BeNull();
    }

    /// <summary>Verifies that the database itself refuses a negative number and a range that ends before it starts.</summary>
    [Fact]
    public async Task Database_NegativeOrBackwardsIndexNumber_IsRefused()
    {
        // Arrange
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);
        await using var connection = await OpenConnectionAsync();

        // Act
        var negative = async () => await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE media_items SET index_number = -1 WHERE id = @Id", new { item.Id }, cancellationToken: Cancel));
        var backwards = async () => await connection.ExecuteAsync(new CommandDefinition(
            "UPDATE media_items SET index_number = 3, index_number_end = 2 WHERE id = @Id", new { item.Id }, cancellationToken: Cancel));

        // Assert
        await negative.Should().ThrowAsync<System.Data.Common.DbException>();
        await backwards.Should().ThrowAsync<System.Data.Common.DbException>();
    }

    /// <summary>Verifies that numbered children come back in number order (10 after 2), then the unnumbered ones by title.</summary>
    [Fact]
    public async Task GetChildrenAsync_NumberedAndUnnumbered_ReturnsNumberOrderThenTitleOrder()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var parent = await SeedItemAsync(library.Id, title: "Season 1");
        var tenth = await AddEpisodeAsync(repository, library.Id, parent.Id, "A tenth", 10);
        var second = await AddEpisodeAsync(repository, library.Id, parent.Id, "Z second", 2);
        var unnumbered = await SeedItemAsync(library.Id, parentId: parent.Id, title: "Extra");

        // Act
        var children = await repository.GetChildrenAsync(parent.Id, Cancel);

        // Assert
        children.Select(child => child.Id).Should().Equal(second.Id, tenth.Id, unnumbered.Id);
    }

    private static async Task<MediaItem> AddEpisodeAsync(IMediaItemRepository repository, Guid libraryId, Guid parentId, string title, int number, int? end = null)
    {
        var episode = MediaItem.Create(
            Guid.CreateVersion7(), libraryId, ItemKind.Episode, title, _added, parentId, indexNumber: number, indexNumberEnd: end).Value;
        (await repository.AddAsync(episode, Cancel)).IsSuccess.Should().BeTrue();
        return episode;
    }

    /// <summary>Verifies that the children of an item come back ordered by sort title, with their ratings.</summary>
    [Fact]
    public async Task GetChildrenAsync_SeveralChildren_ReturnsThemOrderedBySortTitleWithRatings()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var parent = await SeedItemAsync(library.Id, title: "Series");
        var third = await SeedItemAsync(library.Id, parentId: parent.Id, title: "gamma", withRating: true);
        var first = await SeedItemAsync(library.Id, parentId: parent.Id, title: "alpha", withRating: true);
        var second = await SeedItemAsync(library.Id, parentId: parent.Id, title: "Beta");
        await SeedItemAsync(library.Id, title: "Not a child");

        // Act
        var children = await repository.GetChildrenAsync(parent.Id, Cancel);

        // Assert
        children.Should().HaveCount(3);
        children.Select(child => child.Id).Should().Equal(first.Id, second.Id, third.Id);
        children[0].Should().BeEquivalentTo(first);
        children[2].Should().BeEquivalentTo(third);
    }

    /// <summary>Verifies that an item without children has none.</summary>
    [Fact]
    public async Task GetChildrenAsync_NoChildren_ReturnsEmptyList()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id);

        // Act
        var children = await repository.GetChildrenAsync(item.Id, Cancel);

        // Assert
        children.Should().BeEmpty();
    }

    /// <summary>Verifies that deleting an item deletes what is below it and what belongs to them: streams, ratings, playback states.</summary>
    [Fact]
    public async Task DeleteAsync_ItemWithChildrenStreamsAndPlaybackState_DeletesAll()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var states = await GetAsync<IPlaybackStateRepository>();
        var library = await SeedLibraryAsync();
        var account = await SeedAccountAsync();
        var parent = await SeedItemAsync(library.Id, title: "Series", withRating: true);
        var child = await SeedItemAsync(library.Id, library.Roots[0].Id, parent.Id);
        await repository.ReplaceStreamsAsync(child.Id, [TestDataFactory.CreateMediaStream()], Cancel);
        await states.SaveAsync(TestDataFactory.CreatePlaybackState(account.Profiles[0].Id, child.Id), Cancel);

        // Act
        var deleted = await repository.DeleteAsync(parent.Id, Cancel);

        // Assert
        deleted.Should().BeTrue();
        (await repository.GetByIdAsync(parent.Id, Cancel)).Should().BeNull();
        (await repository.GetByIdAsync(child.Id, Cancel)).Should().BeNull();
        (await repository.GetStreamsAsync(child.Id, Cancel)).Should().BeEmpty();
        (await states.GetAsync(account.Profiles[0].Id, child.Id, Cancel)).Should().BeNull();
        await using var connection = await OpenConnectionAsync();
        (await connection.ExecuteScalarAsync<int>(new CommandDefinition(
            "SELECT count(*) FROM media_item_ratings WHERE media_item_id = @Id", new { parent.Id }, cancellationToken: Cancel))).Should().Be(0);
    }

    /// <summary>Verifies that deleting an item nobody stored reports false.</summary>
    [Fact]
    public async Task DeleteAsync_UnknownId_ReturnsFalse()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();

        // Act
        var deleted = await repository.DeleteAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        deleted.Should().BeFalse();
    }

    /// <summary>Verifies that streams of every kind round-trip with all of their fields, ordered by index whatever the order they were given in.</summary>
    [Fact]
    public async Task ReplaceStreamsAsync_StreamsOfEveryKind_ComeBackOrderedByIndex()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id);
        var video = MediaStream.Create(
            0, MediaStreamKind.Video, "h264", "High", 41, 8_000_000, "eng", "Main", isDefault: true,
            width: 1920, height: 1080, frameRate: 23.976, bitDepth: 10, hdr: HdrFormat.Hdr10Plus).Value;
        var audio = MediaStream.Create(1, MediaStreamKind.Audio, "eac3", language: "hrv", isDefault: true, channels: 6, sampleRate: 48_000, bitrate: 640_000).Value;
        var subtitle = MediaStream.Create(2, MediaStreamKind.Subtitle, "subrip", language: "eng", isForced: true).Value;

        // Act
        var result = await repository.ReplaceStreamsAsync(item.Id, [subtitle, video, audio], Cancel);
        var streams = await repository.GetStreamsAsync(item.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        streams.Should().BeEquivalentTo([video, audio, subtitle], options => options.WithStrictOrdering());
    }

    /// <summary>Verifies that a new probe replaces the old streams instead of adding to them.</summary>
    [Fact]
    public async Task ReplaceStreamsAsync_SecondProbe_ReplacesTheFirst()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id);
        await repository.ReplaceStreamsAsync(item.Id, [TestDataFactory.CreateMediaStream(0), TestDataFactory.CreateMediaStream(1)], Cancel);
        var probed = MediaStream.Create(0, MediaStreamKind.Audio, "aac", channels: 2).Value;

        // Act
        await repository.ReplaceStreamsAsync(item.Id, [probed], Cancel);
        var streams = await repository.GetStreamsAsync(item.Id, Cancel);

        // Assert
        streams.Should().BeEquivalentTo([probed]);
    }

    /// <summary>Verifies that an empty probe result clears the streams.</summary>
    [Fact]
    public async Task ReplaceStreamsAsync_EmptyList_RemovesTheStreams()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id);
        await repository.ReplaceStreamsAsync(item.Id, [TestDataFactory.CreateMediaStream()], Cancel);

        // Act
        var result = await repository.ReplaceStreamsAsync(item.Id, [], Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        (await repository.GetStreamsAsync(item.Id, Cancel)).Should().BeEmpty();
    }

    /// <summary>Verifies that streams cannot be stored for an item nobody stored, with or without streams to store.</summary>
    /// <param name="streamCount">How many streams the call brings.</param>
    [Theory]
    [InlineData(0)]
    [InlineData(2)]
    public async Task ReplaceStreamsAsync_UnknownItem_ReturnsNotFound(int streamCount)
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var itemId = Guid.CreateVersion7();
        var streams = Enumerable.Range(0, streamCount).Select(TestDataFactory.CreateMediaStream).ToArray();

        // Act
        var result = await repository.ReplaceStreamsAsync(itemId, streams, Cancel);

        // Assert
        result.IsFailure.Should().BeTrue();
        result.Error.Should().Be(MediaItemErrors.NotFound(itemId));
    }

    /// <summary>Verifies that an item nobody stored has no streams.</summary>
    [Fact]
    public async Task GetStreamsAsync_UnknownItem_ReturnsEmptyList()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();

        // Act
        var streams = await repository.GetStreamsAsync(Guid.CreateVersion7(), Cancel);

        // Assert
        streams.Should().BeEmpty();
    }

    /// <summary>Verifies that an item with every VID-08.1 detail, and its lists, round-trips with all of them.</summary>
    [Fact]
    public async Task AddAsync_ItemWithDetails_ComesBackWithAllOfThem()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = TestDataFactory.CreateMediaItem(library.Id, library.Roots[0].Id).WithDetails(TestDataFactory.CreateMediaItemDetails());

        // Act
        var result = await repository.AddAsync(item, Cancel);
        var stored = await repository.GetByIdAsync(item.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        stored.Should().BeEquivalentTo(item, options => options.WithStrictOrdering());
    }

    /// <summary>Verifies that an episode air date round-trips through the media item row.</summary>
    [Fact]
    public async Task AddAsync_EpisodeAirDate_ComesBackWithTheEpisode()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var airDate = new DateOnly(2024, 3, 14);
        var item = MediaItem.Create(
            Guid.CreateVersion7(), library.Id, ItemKind.Episode, "Pilot", _added,
            rootId: library.Roots[0].Id, path: "Show/Season 1/Pilot.mkv",
            details: MediaItemDetails.Create(episodeAirDate: airDate).Value).Value;

        // Act
        var result = await repository.AddAsync(item, Cancel);
        var stored = await repository.GetByIdAsync(item.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        stored.Should().BeEquivalentTo(item, options => options.WithStrictOrdering());
        stored!.EpisodeAirDate.Should().Be(airDate);
    }

    /// <summary>Verifies that an update replaces the details and every list of the item, and that cleared details come back empty.</summary>
    [Fact]
    public async Task UpdateAsync_DetailsChanged_ReplacesTheListsAndClearsTheRest()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = TestDataFactory.CreateMediaItem(library.Id, library.Roots[0].Id).WithDetails(TestDataFactory.CreateMediaItemDetails());
        await repository.AddAsync(item, Cancel);
        var changed = item.WithDetails(MediaItemDetails.Create(studios: ["Warner Bros."], keywords: ["heist"]).Value);

        // Act
        var result = await repository.UpdateAsync(changed, Cancel);
        var stored = await repository.GetByIdAsync(item.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        stored.Should().BeEquivalentTo(changed, options => options.WithStrictOrdering());
        stored!.ProductionCountries.Should().BeEmpty();
        stored.Networks.Should().BeEmpty();
    }

    /// <summary>Verifies that the children of an item come back with their details, as the item itself does.</summary>
    [Fact]
    public async Task GetChildrenAsync_ChildWithDetails_ComesBackWithThem()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var parent = await SeedItemAsync(library.Id, title: "Series");
        var child = TestDataFactory.CreateMediaItem(library.Id, library.Roots[0].Id, parent.Id).WithDetails(TestDataFactory.CreateMediaItemDetails());
        await repository.AddAsync(child, Cancel);

        // Act
        var children = await repository.GetChildrenAsync(parent.Id, Cancel);

        // Assert
        children.Should().ContainSingle().Which.Should().BeEquivalentTo(child, options => options.WithStrictOrdering());
    }

    /// <summary>Verifies that the VID-08.4 stream fields round-trip: colour, chroma, codec tag, reference frames, channel layout and language tag.</summary>
    [Fact]
    public async Task ReplaceStreamsAsync_StreamDetails_ComeBackWithAllOfThem()
    {
        // Arrange
        var repository = await GetAsync<IMediaItemRepository>();
        var library = await SeedLibraryAsync();
        var item = await SeedItemAsync(library.Id, library.Roots[0].Id);
        var video = MediaStream.Create(
            0, MediaStreamKind.Video, "hevc", "Main 10", 150, 6_000_000, "eng", "Main", isDefault: true,
            width: 3840, height: 2160, frameRate: 23.976, bitDepth: 10, hdr: HdrFormat.Hdr10,
            colorPrimaries: "bt2020", colorTransfer: "smpte2084", colorMatrix: "bt2020nc", colorRange: "limited",
            chromaSubsampling: "4:2:0", codecTag: "hvc1", referenceFrames: 4).Value;
        var audio = MediaStream.Create(1, MediaStreamKind.Audio, "eac3", language: "hr", channels: 6, sampleRate: 48_000, channelLayout: "5.1(side)").Value;

        // Act
        var result = await repository.ReplaceStreamsAsync(item.Id, [video, audio], Cancel);
        var streams = await repository.GetStreamsAsync(item.Id, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        streams.Should().BeEquivalentTo([video, audio], options => options.WithStrictOrdering());
    }
}
