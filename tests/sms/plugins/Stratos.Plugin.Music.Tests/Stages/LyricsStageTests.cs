// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Storage;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Lyrics;
using Stratos.Plugin.Music.Metadata.Lrclib;
using Stratos.Plugin.Music.Model;
using Stratos.Plugin.Music.Stages;
using Stratos.Plugin.Music.Tags;
using Stratos.Plugin.Music.Tests.Metadata;
using Stratos.Sdk;
using Stratos.Sdk.Libraries;

namespace Stratos.Plugin.Music.Tests.Stages;

/// <summary>Tests for <see cref="LyricsStage"/>: a sidecar file, then the tags, then LRCLIB when switched on (MUS-05).</summary>
public sealed class LyricsStageTests : IDisposable
{
    private static readonly DateTimeOffset _now = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "stratos-tests", $"lyrics-{Guid.CreateVersion7():N}");
    private readonly FakeHttpHandler _lrclib = new();
    private readonly ServiceProvider _services;

    /// <summary>Initializes the test's LRCLIB client, switched off unless a test turns it on.</summary>
    public LyricsStageTests() => _services = Services(enabled: false);

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    /// <inheritdoc/>
    public void Dispose()
    {
        _services.Dispose();
        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    /// <summary>Verifies that a .lrc file next to the track wins over the lyrics in its tags, and LRCLIB is not asked.</summary>
    [Fact]
    public async Task RunAsync_SidecarAndEmbedded_TakesTheSidecar()
    {
        // Arrange
        TaggedFile.Create(Path.Combine(_folder, "Arrival/02 Dancing Queen.flac"), file => file.Tag.Lyrics = "Embedded words");
        await File.WriteAllTextAsync(Path.Combine(_folder, "Arrival/02 Dancing Queen.lrc"), "[00:21.50]You can dance\n[00:23.80]You can jive", Cancel);
        using var services = Services(enabled: true);
        var (stage, store, library, track) = World(services, "Arrival/02 Dancing Queen.flac");

        // Act
        var result = await stage.RunAsync(library, track, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        await store.Received(1).SaveLyricsAsync(Arg.Is<TrackLyrics>(lyrics =>
            lyrics.Source == LyricsSource.Sidecar && lyrics.Lines.Count == 2 && lyrics.Plain == "You can dance\nYou can jive"), Cancel);
        _lrclib.Requests.Should().BeEmpty();
    }

    /// <summary>Verifies that the lyrics in the tags are taken when there is no file, plain stays plain, and LRCLIB is not asked.</summary>
    [Fact]
    public async Task RunAsync_EmbeddedOnly_TakesTheTags()
    {
        // Arrange
        TaggedFile.Create(Path.Combine(_folder, "Arrival/03 Song.mp3"), file => file.Tag.Lyrics = "First line\nSecond line");
        var (stage, store, library, track) = World(_services, "Arrival/03 Song.mp3");

        // Act
        await stage.RunAsync(library, track, Cancel);

        // Assert
        await store.Received(1).SaveLyricsAsync(Arg.Is<TrackLyrics>(lyrics =>
            lyrics.Source == LyricsSource.Embedded && !lyrics.IsSynced && lyrics.Plain == "First line\nSecond line"), Cancel);
    }

    /// <summary>Verifies that with LRCLIB off nothing leaves the server and nothing is stored for a track without lyrics.</summary>
    [Fact]
    public async Task RunAsync_NoLyricsLrclibOff_AsksNobody()
    {
        // Arrange
        TaggedFile.Create(Path.Combine(_folder, "Arrival/04 Quiet.ogg"));
        var (stage, store, library, track) = World(_services, "Arrival/04 Quiet.ogg");

        // Act
        var result = await stage.RunAsync(library, track, Cancel);

        // Assert
        result.IsSuccess.Should().BeTrue();
        _lrclib.Requests.Should().BeEmpty();
        await store.DidNotReceiveWithAnyArgs().SaveLyricsAsync(default!, Cancel);
    }

    /// <summary>Verifies that LRCLIB, when on, is asked by the track's signature and its synced lyrics are kept.</summary>
    [Fact]
    public async Task RunAsync_LrclibOn_KeepsItsSyncedLyrics()
    {
        // Arrange
        TaggedFile.Create(Path.Combine(_folder, "Arrival/02 Dancing Queen.mp3"));
        _lrclib.On("api/get", FakeHttpHandler.Json("lrclib-dancing-queen.json"));
        using var services = Services(enabled: true);
        var (stage, store, library, track) = World(services, "Arrival/02 Dancing Queen.mp3", "Dancing Queen", durationMs: 231_400);

        // Act
        await stage.RunAsync(library, track, Cancel);

        // Assert
        var request = _lrclib.Requests.Should().ContainSingle().Subject;
        Uri.UnescapeDataString(request.Uri.Query).Should().Be("?track_name=Dancing Queen&artist_name=ABBA&album_name=Arrival&duration=231");
        request.UserAgent.Should().Contain("StratosMediaServer/0.1");
        await store.Received(1).SaveLyricsAsync(Arg.Is<TrackLyrics>(lyrics =>
            lyrics.Source == LyricsSource.Lrclib && lyrics.Lines[1] == new LyricsLine(23_800, "You can jive")), Cancel);
    }

    /// <summary>Verifies that LRCLIB's "nothing" is remembered and not asked again soon, and that an instrumental is kept as such.</summary>
    [Fact]
    public async Task RunAsync_LrclibNothingOrInstrumental_IsRemembered()
    {
        // Arrange
        TaggedFile.Create(Path.Combine(_folder, "A/01 Unknown.mp3"));
        TaggedFile.Create(Path.Combine(_folder, "A/02 Intermezzo No. 1.mp3"));
        _lrclib.On("Intermezzo", FakeHttpHandler.Json("lrclib-instrumental.json"));
        using var services = Services(enabled: true);
        var (stage, store, library, unknown) = World(services, "A/01 Unknown.mp3", "Unknown");
        var (_, _, _, intermezzo) = World(services, "A/02 Intermezzo No. 1.mp3", "Intermezzo No. 1", store: store, library: library);
        store.GetLyricsAsync(unknown.Id, Arg.Any<CancellationToken>()).Returns(null, TrackLyrics.NotFound(unknown.Id, _now.AddDays(-1)));

        // Act
        await stage.RunAsync(library, unknown, Cancel);
        await stage.RunAsync(library, unknown, Cancel);
        await stage.RunAsync(library, intermezzo, Cancel);

        // Assert
        _lrclib.Requests.Count(request => request.Uri.Query.Contains("Unknown", StringComparison.Ordinal)).Should().Be(1, "the second run believes the recent 'nothing'");
        await store.Received(1).SaveLyricsAsync(Arg.Is<TrackLyrics>(lyrics => lyrics.TrackId == unknown.Id && lyrics.Source == LyricsSource.None), Cancel);
        await store.Received(1).SaveLyricsAsync(Arg.Is<TrackLyrics>(lyrics => lyrics.TrackId == intermezzo.Id && lyrics.IsInstrumental && lyrics.Plain == null), Cancel);
    }

    private ServiceProvider Services(bool enabled)
    {
        var services = new ServiceCollection();
        services.AddLogging();
        services.AddLrclib(new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Lrclib:Enabled"] = enabled ? "true" : "false",
            ["Lrclib:BaseUrl"] = "https://lrclib.test/",
            ["Lrclib:MinRequestInterval"] = "00:00:00.001",
            ["Lrclib:RetryBaseDelay"] = "00:00:00.001",
        }).Build());
        services.AddHttpClient(LrclibClient.HttpClientName).ConfigurePrimaryHttpMessageHandler(() => _lrclib);
        return services.BuildServiceProvider();
    }

    private (LyricsStage Stage, IMusicStore Store, Library Library, MediaItem Track) World(
        ServiceProvider services, string path, string title = "Song", long? durationMs = null, IMusicStore? store = null, Library? library = null)
    {
        var root = library?.Roots[0] ?? LibraryRoot.Create(Guid.CreateVersion7(), StorageKind.Local, _folder).Value;
        library ??= Library.Create(Guid.CreateVersion7(), "Music", MediaType.Music, [root], "music", _now).Value;
        var album = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Album, "Arrival", _now).Value;
        var track = MediaItem.Create(Guid.CreateVersion7(), library.Id, ItemKind.Track, title, _now, album.Id, rootId: root.Id, path: path, durationMs: durationMs).Value;
        var items = Substitute.For<IMediaItemRepository>();
        items.GetByIdAsync(album.Id, Arg.Any<CancellationToken>()).Returns(album);
        store ??= Substitute.For<IMusicStore>();
        store.GetTrackAsync(track.Id, Arg.Any<CancellationToken>()).Returns(new TrackDetails(track.Id) { ArtistCredit = "ABBA" });
        var clock = Substitute.For<TimeProvider>();
        clock.GetUtcNow().Returns(_now);
        var stage = new LyricsStage(items, store, new TagLibTagReader(), new StorageRootResolver(Substitute.For<IStorageCredentialStore>()), [new FolderStorage(_folder)], services.GetRequiredService<LrclibClient>(), clock, NullLogger<LyricsStage>.Instance);
        return (stage, store, library, track);
    }
}
