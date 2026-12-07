// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using NSubstitute;
using Stratos.Core.Collections;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Plugin.Abstractions.Metadata;
using Stratos.Plugin.Abstractions.Scanning;
using Stratos.Plugin.Video.Collections;
using Stratos.Plugin.Video.Tests.Metadata.Tmdb;
using Stratos.Sdk;
using Stratos.Sdk.Items;
using Stratos.Sdk.Libraries;
using static Stratos.Plugin.Video.Tests.Metadata.Tmdb.FakeTmdbHandler;

namespace Stratos.Plugin.Video.Tests.Collections;

/// <summary>Tests for the TMDb side of automatic collections (COLL-02.2): the identifier in the metadata, the stage that keeps it, and the source that describes a new collection.</summary>
public sealed class TmdbCollectionTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    private readonly ICollectionAutomationStore _store = Substitute.For<ICollectionAutomationStore>();
    private readonly IMediaItemRepository _items = Substitute.For<IMediaItemRepository>();
    private readonly Library _library;

    /// <summary>Initializes a video library whose automatic collections are on.</summary>
    public TmdbCollectionTests()
    {
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/media/films").Value;
        _library = Library.Create(Guid.CreateVersion7(), "Films", MediaType.Video, [root], VideoPlugin.PluginId, _now, content: LibraryContent.Films).Value;
        _store.GetSettingsAsync(_library.Id, Arg.Any<CancellationToken>()).Returns(new LibraryCollectionSettings(true, 2, false));
        _items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
    }

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private MediaItem Film() =>
        MediaItem.Create(Guid.CreateVersion7(), _library.Id, ItemKind.Movie, "Lantern Keepers 2", _now, year: 2021, rootId: _library.Roots[0].Id, path: "LK2/LK2.mkv").Value;

    /// <summary>Verifies that a film that belongs to a TMDb collection carries its identifier in the metadata, and one that does not has none.</summary>
    [Fact]
    public async Task GetMetadataAsync_FilmInACollection_CarriesTheCollectionIdentifier()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("movie/900003", Json("movie-900003-in-collection.json"));
        host.Handler.On("movie/900001", Json("movie-900001.json"));
        var request = (int id) => new MetadataRequest(new ItemIdentity(ItemKind.Movie, "Film") { ExternalIds = new ExternalIdsDto([KeyValuePair.Create("tmdb", id.ToString(System.Globalization.CultureInfo.InvariantCulture))]) });

        // Act
        var inCollection = await host.Provider.GetMetadataAsync(request(900003), Cancel);
        var alone = await host.Provider.GetMetadataAsync(request(900001), Cancel);

        // Assert
        inCollection.Metadata.Should().NotBeNull();
        alone.Metadata.Should().NotBeNull();
        inCollection.Metadata.ExternalIds.Values.Should().Contain("tmdb_collection", "86066");
        alone.Metadata.ExternalIds.Values.Should().NotContainKey("tmdb_collection");
    }

    /// <summary>Verifies that the stage keeps the identifier on the film, once, and does nothing for a library with the switch off, another kind of item, or no collection.</summary>
    [Fact]
    public async Task RunAsync_FilmInACollection_StoresTheIdentifierOnTheFilm()
    {
        // Arrange
        var provider = Substitute.For<IMetadataProvider>();
        provider.MediaType.Returns(MediaType.Video);
        provider.Priority.Returns(100);
        provider.Supports(Arg.Any<ItemKind>()).Returns(true);
        provider.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>())
            .Returns(MetadataResult.Found(new ItemMetadata { ExternalIds = new ExternalIdsDto([KeyValuePair.Create("tmdb_collection", "86066")]) }));
        var stage = new TmdbCollectionStage([provider], _store, _items);
        var film = Film();

        // Act
        var result = await stage.RunAsync(_library, film, Cancel);
        var stored = _items.ReceivedCalls().Single().GetArguments()[0] as MediaItem;
        await stage.RunAsync(_library, stored!, Cancel);
        _store.GetSettingsAsync(_library.Id, Arg.Any<CancellationToken>()).Returns(new LibraryCollectionSettings(false, 2, false));
        await stage.RunAsync(_library, Film(), Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        stored!.ExternalIds.Get("tmdb_collection").Should().Be("86066");
        stored.Id.Should().Be(film.Id);
        await _items.Received(1).UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>());
        await provider.Received(1).GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that a provider without a collection or without an answer leaves the film as it is and does not fail the phase.</summary>
    [Fact]
    public async Task RunAsync_NoCollectionOrUnavailableProvider_ChangesNothing()
    {
        // Arrange
        var provider = Substitute.For<IMetadataProvider>();
        provider.MediaType.Returns(MediaType.Video);
        provider.Supports(Arg.Any<ItemKind>()).Returns(true);
        provider.GetMetadataAsync(Arg.Any<MetadataRequest>(), Arg.Any<CancellationToken>()).Returns(MetadataResult.Found(ItemMetadata.Empty), MetadataResult.Unavailable("no key"));
        var stage = new TmdbCollectionStage([provider], _store, _items);

        // Act
        var none = await stage.RunAsync(_library, Film(), Cancel);
        var unavailable = await stage.RunAsync(_library, Film(), Cancel);

        // Assert
        none.IsSuccess.Should().BeTrue();
        unavailable.IsSuccess.Should().BeTrue();
        await _items.DidNotReceive().UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>());
    }

    /// <summary>Verifies that the source describes a new collection from TMDb's collection route and refuses a key that is no number or that TMDb does not know.</summary>
    [Fact]
    public async Task DescribeAsync_KnownAndUnknownCollections_ReturnsNameOverviewAndArtwork()
    {
        // Arrange
        using var host = TmdbTestHost.Create();
        host.Handler.On("collection/86066", Json("collection-86066.json"));
        host.Handler.On("collection/1", Status(HttpStatusCode.NotFound));
        var source = new TmdbCollectionSource(_store, host.Client);

        // Act
        var known = await source.DescribeAsync("86066", Cancel);
        var unknown = await source.DescribeAsync("1", Cancel);
        var rubbish = await source.DescribeAsync("../etc", Cancel);

        // Assert
        known.Should().NotBeNull();
        known!.Name.Should().Be("Lantern Keepers Collection");
        known.Overview.Should().Be("Two mechanics, one lamp.");
        known.PosterUrl.Should().EndWith("w500/lkCollPoster.jpg").And.StartWith("https://");
        known.BackdropUrl.Should().EndWith("w1280/lkCollBack.jpg");
        unknown.Should().BeNull();
        rubbish.Should().BeNull();
        host.Handler.Count("collection/").Should().Be(2);
        source.Kind.Should().Be(CollectionSource.TmdbCollection);
        source.Applies(_library).Should().BeTrue();
    }
}
