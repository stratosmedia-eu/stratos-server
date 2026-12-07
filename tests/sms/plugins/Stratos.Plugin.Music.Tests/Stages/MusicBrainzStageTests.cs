// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Results;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Model;
using Stratos.Plugin.Music.Stages;
using Stratos.Plugin.Music.Tests.Metadata;
using Stratos.Plugin.Music.Tests.Metadata.MusicBrainz;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Music.Tests.Stages;

/// <summary>Tests for <see cref="MusicBrainzStage"/> and the Cover Art Archive address (MUS-03), with recorded answers.</summary>
public sealed class MusicBrainzStageTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);
    private static readonly Guid _wall = Guid.Parse("a1b2c3d4-0000-4000-8000-000000000001");

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <summary>Verifies that an album the tags did not identify is searched, and the match fills only what the tags left empty.</summary>
    [Fact]
    public async Task RunAsync_AlbumWithoutRelease_SearchesAndFillsTheGaps()
    {
        // Arrange
        using var host = MusicBrainzTestHost.Create();
        host.Handler.On("release/?query=", FakeHttpHandler.Json("mb-search-arrival.json"));
        var (library, album, track, items, store) = World("Arrival", new AlbumDetailsSeed("ABBA", ReleaseDate: "1976"), trackCount: 2);
        var stage = new MusicBrainzStage(items, store, host.Client, TimeProvider.System, NullLogger<MusicBrainzStage>.Instance);

        // Act
        var result = await stage.RunAsync(library, track, Cancel);
        var again = await stage.RunAsync(library, track, Cancel);

        // Assert
        (result.IsSuccess, again.IsSuccess).Should().Be((true, true));
        host.Handler.Requests.Should().ContainSingle("an album is handled once per scan");
        await store.Received(1).SaveAlbumAsync(Arg.Is<AlbumDetails>(details =>
            details.MusicBrainzReleaseId == Guid.Parse("33333333-3333-4333-8333-333333333333")
            && details.MusicBrainzReleaseGroupId == Guid.Parse("22222222-2222-4222-8222-222222222222")
            && details.ReleaseDate == "1976"
            && details.PrimaryType == AlbumPrimaryType.Album), Cancel);
        await items.Received(1).UpdateAsync(Arg.Is<MediaItem>(item =>
            item.Id == album.Id && item.ExternalIds.Get(ExternalIdKeys.ReleaseGroup) == "22222222-2222-4222-8222-222222222222"), Cancel);
    }

    /// <summary>Verifies that an album tagged with a release but no release group is looked up by its release.</summary>
    [Fact]
    public async Task RunAsync_ReleaseWithoutGroup_LooksUpTheRelease()
    {
        // Arrange
        using var host = MusicBrainzTestHost.Create();
        host.Handler.On($"release/{_wall:D}", FakeHttpHandler.Json("mb-release-wall.json"));
        var (library, _, track, items, store) = World("The Wall", new AlbumDetailsSeed("Pink Floyd", Release: _wall), trackCount: 26);
        var stage = new MusicBrainzStage(items, store, host.Client, TimeProvider.System, NullLogger<MusicBrainzStage>.Instance);

        // Act
        var result = await stage.RunAsync(library, track, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await store.Received(1).SaveAlbumAsync(Arg.Is<AlbumDetails>(details =>
            details.MusicBrainzReleaseId == _wall && details.MusicBrainzReleaseGroupId == Guid.Parse("66666666-6666-4666-8666-666666666666")
            && details.ReleaseDate == "1979-11-30"), Cancel);
    }

    /// <summary>Verifies that an unreachable MusicBrainz fails the stage for a retry, and that a switched-off client is no failure.</summary>
    [Fact]
    public async Task RunAsync_UnreachableOrOff_RetryOrNothing()
    {
        // Arrange
        using var host = MusicBrainzTestHost.Create(new Dictionary<string, string?> { ["MaxRetries"] = "0" });
        host.Handler.On("release/?query=", FakeHttpHandler.Status(System.Net.HttpStatusCode.ServiceUnavailable));
        using var off = MusicBrainzTestHost.Create(new Dictionary<string, string?> { ["Enabled"] = "false" });
        var (library, _, track, items, store) = World("Arrival", new AlbumDetailsSeed("ABBA"), trackCount: 2);

        // Act
        var unreachable = await new MusicBrainzStage(items, store, host.Client, TimeProvider.System, NullLogger<MusicBrainzStage>.Instance).RunAsync(library, track, Cancel);
        var switchedOff = await new MusicBrainzStage(items, store, off.Client, TimeProvider.System, NullLogger<MusicBrainzStage>.Instance).RunAsync(library, track, Cancel);

        // Assert
        unreachable.Error.Should().Be(MusicErrors.LookupUnavailable);
        switchedOff.IsSuccess.Should().BeTrue();
        await store.DidNotReceiveWithAnyArgs().SaveAlbumAsync(default!, Cancel);
    }

    /// <summary>Verifies the Cover Art Archive address: the release's front cover, else the release group's, else none.</summary>
    [Fact]
    public void CoverArtAddress_Ids_PreferTheRelease()
    {
        // Arrange
        var group = Guid.Parse("66666666-6666-4666-8666-666666666666");

        // Act
        var byRelease = MusicImagesStage.CoverArtAddress("https://coverartarchive.org", _wall, group);
        var byGroup = MusicImagesStage.CoverArtAddress("https://coverartarchive.org/", null, group);
        var none = MusicImagesStage.CoverArtAddress("https://coverartarchive.org/", null, null);
        var plain = MusicImagesStage.CoverArtAddress("http://coverartarchive.org/", _wall, null);

        // Assert
        byRelease.Should().Be($"https://coverartarchive.org/release/{_wall:D}/front-500");
        byGroup.Should().Be($"https://coverartarchive.org/release-group/{group:D}/front-500");
        (none, plain).Should().Be((null, null));
    }

    private static (Library Library, MediaItem Album, MediaItem Track, IMediaItemRepository Items, IMusicStore Store) World(string title, AlbumDetailsSeed seed, int trackCount)
    {
        var root = LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, "/music").Value;
        var library = Library.Create(Guid.CreateVersion7(), "Music", MediaType.Music, [root], "music", _now).Value;
        var album = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Album, title, _now).Value;
        var tracks = Enumerable.Range(1, trackCount)
            .Select(number => MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Track, $"Track {number}", _now, album.Id, rootId: root.Id, path: $"{title}/{number:D2}.flac").Value)
            .ToArray();
        var items = Substitute.For<IMediaItemRepository>();
        items.GetByIdAsync(album.Id, Arg.Any<CancellationToken>()).Returns(album);
        items.GetChildrenAsync(album.Id, Arg.Any<CancellationToken>()).Returns(tracks);
        items.UpdateAsync(Arg.Any<MediaItem>(), Arg.Any<CancellationToken>()).Returns(Result.Success());
        var store = Substitute.For<IMusicStore>();
        store.GetAlbumAsync(album.Id, Arg.Any<CancellationToken>()).Returns(new AlbumDetails(album.Id, library.Id, "key", seed.AlbumArtist)
        {
            MusicBrainzReleaseId = seed.Release,
            ReleaseDate = seed.ReleaseDate,
        });
        return (library, album, tracks[0], items, store);
    }

    private sealed record AlbumDetailsSeed(string AlbumArtist, Guid? Release = null, string? ReleaseDate = null);
}
