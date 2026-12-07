// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Plugin.Music.Analysis;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Lyrics;
using Stratos.Plugin.Music.Model;
using Stratos.Sdk;
using Stratos.Sdk.Music;

namespace Stratos.Core.Database.Testing.Contracts.Music;

/// <summary>
/// The behavior <see cref="IMusicStore"/> must have on every database provider (MUS-01). Each provider's test project
/// derives one class from it.
/// </summary>
/// <param name="database">The database of the deriving test class, with the music tables.</param>
public abstract class MusicStoreContract(MusicTestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies that a new credit is stored, and the same credit again finds that artist instead of adding one.</summary>
    [Fact]
    public async Task EnsureArtistAsync_SameNameTwice_StoresOneArtist()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        var first = MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, new ArtistCredit("Arvo Pärt"), _added);

        // Act
        var stored = await store.EnsureArtistAsync(first, Cancel);
        var again = await store.EnsureArtistAsync(
            MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, new ArtistCredit("  arvo   PÄRT "), _added.AddDays(1)), Cancel);

        // Assert
        stored.Should().Be(first);
        again.Should().Be(first);
        (await store.ListArtistsAsync(library.Id, Cancel)).Should().ContainSingle();
    }

    /// <summary>Verifies that the same name in two libraries is two artists, and a MusicBrainz ID tells apart two artists of one name.</summary>
    [Fact]
    public async Task EnsureArtistAsync_OtherLibraryOrOtherMusicBrainzId_StoresSeparateArtists()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        var other = await SeedMusicLibraryAsync();

        // Act
        var byName = await store.EnsureArtistAsync(MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, new ArtistCredit("Nirvana"), _added), Cancel);
        var inOther = await store.EnsureArtistAsync(MusicArtist.FromCredit(Guid.CreateVersion7(), other.Id, new ArtistCredit("Nirvana"), _added), Cancel);
        var american = await store.EnsureArtistAsync(
            MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, new ArtistCredit("Nirvana", musicBrainzArtistId: Guid.Parse("5b11f4ce-a62d-471e-81fc-a69a8278c7da")), _added), Cancel);
        var british = await store.EnsureArtistAsync(
            MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, new ArtistCredit("Nirvana", musicBrainzArtistId: Guid.Parse("9282c8b4-ca0b-4c6b-b7e3-4f7762dfc4d6")), _added), Cancel);

        // Assert
        new[] { byName.Id, inOther.Id, american.Id, british.Id }.Should().OnlyHaveUniqueItems();
        american.MusicBrainzArtistId.Should().Be(Guid.Parse("5b11f4ce-a62d-471e-81fc-a69a8278c7da"));
        (await store.GetArtistAsync(british.Id, Cancel)).Should().Be(british);
        (await store.ListArtistsAsync(library.Id, Cancel)).Should().HaveCount(3);
    }

    /// <summary>Verifies that a library's artists come in sort-name order, linguistic for letters outside ASCII.</summary>
    [Fact]
    public async Task ListArtistsAsync_SeveralArtists_ComeInSortNameOrder()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        foreach (var credit in new[] { new ArtistCredit("The Beatles", "Beatles, The"), new ArtistCredit("Zabranjeno pušenje"), new ArtistCredit("Čola, Zdravko") })
        {
            await store.EnsureArtistAsync(MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, credit, _added), Cancel);
        }

        // Act
        var artists = await store.ListArtistsAsync(library.Id, Cancel);

        // Assert
        artists.Select(artist => artist.Name).Should().Equal("The Beatles", "Čola, Zdravko", "Zabranjeno pušenje");
    }

    /// <summary>Verifies that an album's details, artists in credit order, named discs, and genres come back as saved, and are found by grouping key.</summary>
    [Fact]
    public async Task SaveAlbumAsync_FullDetails_RoundTrips()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        var album = await SeedItemAsync(library.Id, ItemKind.Album, "Bridge over Troubled Water");
        var paul = await EnsureAsync(store, library.Id, "Paul Simon");
        var art = await EnsureAsync(store, library.Id, "Art Garfunkel");
        var details = new AlbumDetails(album.Id, library.Id, "release:c3ee1f2a", "Simon & Garfunkel")
        {
            ArtistIds = [paul.Id, art.Id],
            PrimaryType = AlbumPrimaryType.Album,
            ReleaseDate = "2011-03",
            OriginalYear = 1970,
            MusicBrainzReleaseId = Guid.Parse("c3ee1f2a-3f7c-4d1e-8a8e-0d7b6f3c9a11"),
            MusicBrainzReleaseGroupId = Guid.Parse("0c5ad2bd-5d8b-4a55-8b0b-2f6f1b3a7e22"),
            Discs = [new MusicDisc(2, "Bonus Tracks"), new MusicDisc(1, "The Album")],
            Genres = ["Folk Rock", "folk rock", "Pop"],
        };

        // Act
        await store.SaveAlbumAsync(details, Cancel);
        var stored = await store.GetAlbumAsync(album.Id, Cancel);
        var found = await store.FindAlbumAsync(library.Id, "release:c3ee1f2a", Cancel);

        // Assert
        found.Should().Be(album.Id);
        stored.Should().BeEquivalentTo(details with
        {
            Discs = [new MusicDisc(1, "The Album"), new MusicDisc(2, "Bonus Tracks")],
            Genres = ["Folk Rock", "Pop"],
        }, options => options.WithStrictOrdering());
    }

    /// <summary>Verifies that saving an album again replaces its artists, discs, and genres, and keeps a compilation without artists.</summary>
    [Fact]
    public async Task SaveAlbumAsync_Again_ReplacesEverything()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        var album = await SeedItemAsync(library.Id, ItemKind.Album, "Pulp Fiction");
        var artist = await EnsureAsync(store, library.Id, "Dick Dale");
        await store.SaveAlbumAsync(new AlbumDetails(album.Id, library.Id, "a", "Dick Dale") { ArtistIds = [artist.Id], Discs = [new MusicDisc(1, "One")], Genres = ["Surf"] }, Cancel);
        var compilation = new AlbumDetails(album.Id, library.Id, "b", "Various Artists") { IsCompilation = true, PrimaryType = AlbumPrimaryType.Album };

        // Act
        await store.SaveAlbumAsync(compilation, Cancel);
        var stored = await store.GetAlbumAsync(album.Id, Cancel);

        // Assert
        stored.Should().BeEquivalentTo(compilation);
        (await store.FindAlbumAsync(library.Id, "a", Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that two albums of one library cannot share a grouping key, while another library may use it.</summary>
    [Fact]
    public async Task SaveAlbumAsync_GroupingKeyTakenInLibrary_Throws()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        var other = await SeedMusicLibraryAsync();
        var first = await SeedItemAsync(library.Id, ItemKind.Album, "One");
        var second = await SeedItemAsync(library.Id, ItemKind.Album, "Two");
        var elsewhere = await SeedItemAsync(other.Id, ItemKind.Album, "Three");
        await store.SaveAlbumAsync(new AlbumDetails(first.Id, library.Id, "same", "Someone"), Cancel);

        // Act
        var taken = () => store.SaveAlbumAsync(new AlbumDetails(second.Id, library.Id, "same", "Someone"), Cancel);
        var otherLibrary = () => store.SaveAlbumAsync(new AlbumDetails(elsewhere.Id, other.Id, "same", "Someone"), Cancel);

        // Assert
        await taken.Should().ThrowAsync<DbException>();
        await otherLibrary.Should().NotThrowAsync();
    }

    /// <summary>Verifies that album details cannot name a library other than the album item's own (D-13).</summary>
    [Fact]
    public async Task SaveAlbumAsync_LibraryOtherThanTheItems_Throws()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        var other = await SeedMusicLibraryAsync();
        var album = await SeedItemAsync(library.Id, ItemKind.Album, "Kind of Blue");

        // Act
        var act = () => store.SaveAlbumAsync(new AlbumDetails(album.Id, other.Id, "k", "Miles Davis"), Cancel);

        // Assert
        await act.Should().ThrowAsync<DbException>();
    }

    /// <summary>Verifies that a classical track's work, movement, roles in credit order, codes, and genres come back as saved.</summary>
    [Fact]
    public async Task SaveTrackAsync_ClassicalTrack_RoundTrips()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        var album = await SeedItemAsync(library.Id, ItemKind.Album, "Symphonie Nr. 9");
        var track = await SeedItemAsync(library.Id, ItemKind.Track, "IV. Presto – Allegro assai", album.Id);
        var beethoven = await EnsureAsync(store, library.Id, "Ludwig van Beethoven");
        var karajan = await EnsureAsync(store, library.Id, "Herbert von Karajan");
        var berliner = await EnsureAsync(store, library.Id, "Berliner Philharmoniker");
        var soprano = await EnsureAsync(store, library.Id, "Gundula Janowitz");
        var details = new TrackDetails(track.Id, discNumber: 2)
        {
            ArtistCredit = "Berliner Philharmoniker, Herbert von Karajan",
            Artists =
            [
                new TrackArtist(berliner.Id, ArtistRole.Artist),
                new TrackArtist(karajan.Id, ArtistRole.Artist),
                new TrackArtist(beethoven.Id, ArtistRole.Composer),
                new TrackArtist(karajan.Id, ArtistRole.Conductor),
                new TrackArtist(berliner.Id, ArtistRole.Performer),
                new TrackArtist(soprano.Id, ArtistRole.Performer),
            ],
            Work = "Symphony No. 9 in D minor, Op. 125",
            MovementName = "Presto – Allegro assai",
            MovementNumber = 4,
            MovementCount = 4,
            Isrc = "DEF056300412",
            MusicBrainzRecordingId = Guid.Parse("8a1d5b3e-1c2d-4e5f-9a8b-7c6d5e4f3a21"),
            MusicBrainzTrackId = Guid.Parse("1b2c3d4e-5f60-4718-92a3-b4c5d6e7f809"),
            Genres = ["Classical"],
        };

        // Act
        await store.SaveTrackAsync(details, Cancel);
        var stored = await store.GetTrackAsync(track.Id, Cancel);

        // Assert
        stored.Should().BeEquivalentTo(details, options => options.WithStrictOrdering());
    }

    /// <summary>Verifies that saving a track again replaces its artists and genres, and that a bare track keeps its defaults.</summary>
    [Fact]
    public async Task SaveTrackAsync_Again_ReplacesArtistsAndGenres()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        var track = await SeedItemAsync(library.Id, ItemKind.Track, "Get Lucky");
        var daftPunk = await EnsureAsync(store, library.Id, "Daft Punk");
        await store.SaveTrackAsync(new TrackDetails(track.Id) { Artists = [new TrackArtist(daftPunk.Id, ArtistRole.Artist)], Genres = ["Disco"] }, Cancel);
        var bare = new TrackDetails(track.Id);

        // Act
        await store.SaveTrackAsync(bare, Cancel);
        var stored = await store.GetTrackAsync(track.Id, Cancel);

        // Assert
        stored.Should().BeEquivalentTo(bare);
        (await store.GetTrackAsync(Guid.CreateVersion7(), Cancel)).Should().BeNull();
    }

    /// <summary>Verifies that deleting an album item removes its details and its tracks' details, and that only uncredited artists are then deleted.</summary>
    [Fact]
    public async Task DeleteUnusedArtistsAsync_AfterAlbumDeleted_KeepsOnlyCreditedArtists()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var items = await GetAsync<IMediaItemRepository>();
        var library = await SeedMusicLibraryAsync();
        var gone = await SeedItemAsync(library.Id, ItemKind.Album, "Gone");
        var goneTrack = await SeedItemAsync(library.Id, ItemKind.Track, "Gone Track", gone.Id);
        var kept = await SeedItemAsync(library.Id, ItemKind.Track, "Kept Track");
        var leaving = await EnsureAsync(store, library.Id, "Leaving");
        var staying = await EnsureAsync(store, library.Id, "Staying");
        await store.SaveAlbumAsync(new AlbumDetails(gone.Id, library.Id, "gone", "Leaving") { ArtistIds = [leaving.Id] }, Cancel);
        await store.SaveTrackAsync(new TrackDetails(goneTrack.Id) { Artists = [new TrackArtist(leaving.Id, ArtistRole.Artist)] }, Cancel);
        await store.SaveTrackAsync(new TrackDetails(kept.Id) { Artists = [new TrackArtist(staying.Id, ArtistRole.Composer)] }, Cancel);

        // Act
        await items.DeleteAsync(gone.Id, Cancel);
        var deleted = await store.DeleteUnusedArtistsAsync(library.Id, Cancel);

        // Assert
        deleted.Should().Be(1);
        (await store.GetAlbumAsync(gone.Id, Cancel)).Should().BeNull();
        (await store.GetTrackAsync(goneTrack.Id, Cancel)).Should().BeNull();
        (await store.ListArtistsAsync(library.Id, Cancel)).Select(artist => artist.Id).Should().Equal(staying.Id);
    }

    /// <summary>Verifies that synced, plain, instrumental, and "none" lyrics come back as saved, the last save winning (MUS-05).</summary>
    [Fact]
    public async Task SaveLyricsAsync_EveryKind_RoundTrips()
    {
        // Arrange
        var store = await database.GetMusicStoreAsync(Cancel);
        var library = await SeedMusicLibraryAsync();
        var synced = await SeedItemAsync(library.Id, ItemKind.Track, "Dancing Queen");
        var plain = await SeedItemAsync(library.Id, ItemKind.Track, "Plain");
        var instrumental = await SeedItemAsync(library.Id, ItemKind.Track, "Intermezzo");
        var none = await SeedItemAsync(library.Id, ItemKind.Track, "Silence");
        var syncedLyrics = TrackLyrics.FromText(synced.Id, LyricsSource.Lrclib, "[00:21.50]You can dance\n[01:02.03]Čuj, ples", _added)!;
        var plainLyrics = TrackLyrics.FromText(plain.Id, LyricsSource.Sidecar, "Verse\n\nChorus", _added)!;
        var instrumentalLyrics = new TrackLyrics(instrumental.Id, LyricsSource.Lrclib, [], null, true, _added);
        await store.SaveLyricsAsync(TrackLyrics.FromText(synced.Id, LyricsSource.Embedded, "old", _added)!, Cancel);

        // Act
        await store.SaveLyricsAsync(syncedLyrics, Cancel);
        await store.SaveLyricsAsync(plainLyrics, Cancel);
        await store.SaveLyricsAsync(instrumentalLyrics, Cancel);
        await store.SaveLyricsAsync(TrackLyrics.NotFound(none.Id, _added), Cancel);

        // Assert
        (await store.GetLyricsAsync(synced.Id, Cancel)).Should().BeEquivalentTo(syncedLyrics, options => options.WithStrictOrdering());
        (await store.GetLyricsAsync(plain.Id, Cancel)).Should().BeEquivalentTo(plainLyrics);
        (await store.GetLyricsAsync(instrumental.Id, Cancel)).Should().BeEquivalentTo(instrumentalLyrics);
        (await store.GetLyricsAsync(none.Id, Cancel))!.Source.Should().Be(LyricsSource.None);
        (await store.GetLyricsAsync(Guid.CreateVersion7(), Cancel)).Should().BeNull();
    }

    private async Task<Library> SeedMusicLibraryAsync()
    {
        var library = TestDataFactory.CreateLibrary(mediaType: MediaType.Music);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        return library;
    }

    private async Task<MediaItem> SeedItemAsync(Guid libraryId, ItemKind kind, string title, Guid? parentId = null)
    {
        var item = MediaItem.Create(Guid.CreateVersion7(), libraryId, kind, title, _added, parentId).Value;
        (await (await GetAsync<IMediaItemRepository>()).AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
        return item;
    }

    private static Task<MusicArtist> EnsureAsync(IMusicStore store, Guid libraryId, string name) =>
        store.EnsureArtistAsync(MusicArtist.FromCredit(Guid.CreateVersion7(), libraryId, new ArtistCredit(name), _added), Cancel);

    /// <summary>
    /// Verifies the analysis store (MUS-04): a track's loudness and waveform come back as saved (peaks byte for byte), the last
    /// save wins, a list lookup returns only the tracks that were analysed, and an album's loudness round-trips.
    /// </summary>
    [Fact]
    public async Task AnalysisStore_TracksAndAlbum_RoundTrip()
    {
        // Arrange
        var store = await database.GetMusicAsync<IAnalysisStore>(Cancel);
        var library = await SeedMusicLibraryAsync();
        var album = await SeedItemAsync(library.Id, ItemKind.Album, "Album");
        var first = await SeedItemAsync(library.Id, ItemKind.Track, "Prva");
        var second = await SeedItemAsync(library.Id, ItemKind.Track, "Druga");
        var untouched = await SeedItemAsync(library.Id, ItemKind.Track, "Treća");
        byte[] peaks = [0, 1, 128, 255];
        var firstAnalysis = new TrackAnalysis(first.Id, "key-1", 215_000, -14.2, 6.5, -0.8, peaks, _added);

        // Act
        await store.SaveTrackAsync(firstAnalysis with { AnalysisKey = "old", IntegratedLufs = -30 }, Cancel);
        await store.SaveTrackAsync(firstAnalysis, Cancel);
        await store.SaveTrackAsync(new TrackAnalysis(second.Id, "key-2", 180_000, -9.0, 3.0, null, [7], _added), Cancel);
        var many = await store.GetTracksAsync([first.Id, second.Id, untouched.Id], Cancel);
        var loudness = AlbumLoudness.From(album.Id, many, _added);
        await store.SaveAlbumAsync(loudness with { IntegratedLufs = -20 }, Cancel);
        await store.SaveAlbumAsync(loudness, Cancel);

        // Assert
        (await store.GetTrackAsync(first.Id, Cancel)).Should().BeEquivalentTo(firstAnalysis, options => options.WithStrictOrdering());
        (await store.GetTrackAsync(untouched.Id, Cancel)).Should().BeNull();
        many.Select(analysis => analysis.TrackId).Should().BeEquivalentTo([first.Id, second.Id]);
        many.Single(analysis => analysis.TrackId == second.Id).TruePeakDbtp.Should().BeNull();
        (await store.GetTracksAsync([], Cancel)).Should().BeEmpty();
        (await store.GetAlbumAsync(album.Id, Cancel)).Should().BeEquivalentTo(loudness);
        loudness.TrackCount.Should().Be(2);
        loudness.IntegratedLufs.Should().BeInRange(-14.2, -9.0);
    }
}
