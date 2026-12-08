// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Stratos.Core.Accounts;
using Stratos.Core.Items;
using Stratos.Core.Libraries;
using Stratos.Core.Music;
using Stratos.Core.Playback;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Lyrics;
using Stratos.Plugin.Music.Model;
using Stratos.Plugin.Music.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Music;

namespace Stratos.Core.Database.Testing.Contracts.Music;

/// <summary>
/// The behavior of the music API's reads and of the playlist store on every database provider (MUS-07): every statement
/// runs at least once, and nothing outside the given libraries is ever returned (D-13).
/// </summary>
/// <param name="database">The database of the deriving test class, with the music tables.</param>
public abstract class MusicQueriesContract(MusicTestDatabase database) : RepositoryContract(database)
{
    private static readonly DateTimeOffset _added = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);

    /// <summary>Verifies artists (search, album artists only), albums (filters, orders, appears on), album detail, tracks in asked order, genres, and the library boundary.</summary>
    [Fact]
    public async Task Reads_SeededLibraries_StayInsideTheGivenLibraries()
    {
        // Arrange
        var queries = await database.GetMusicAsync<IMusicQueries>(Cancel);
        var seen = await SeedAsync("Čarobnjak");
        var hidden = await SeedAsync("Hidden");
        Guid[] visible = [seen.LibraryId];
        var account = await SeedAccountAsync(hasAllLibraries: false);
        await (await GetAsync<ILibraryAccessStore>()).ReplaceAsync(account.Id, visible, Cancel);
        var catalog = await database.GetMusicAsync<IMusicCatalogQueries>(Cancel);

        // Act
        var (artists, artistTotal) = await queries.ListArtistsAsync(new ArtistQuery(visible) { AlbumArtistsOnly = true }, Cancel);
        var (searched, _) = await queries.ListArtistsAsync(new ArtistQuery(visible) { Search = "čaro" }, Cancel);
        var (byYear, albumTotal) = await queries.ListAlbumsAsync(new AlbumQuery(visible) { Sort = AlbumSort.Year, Descending = true }, Cancel);
        var (byTitle, _) = await queries.ListAlbumsAsync(new AlbumQuery(visible) { Sort = AlbumSort.Title, Limit = 1, Offset = 1 }, Cancel);
        var (byGenre, _) = await queries.ListAlbumsAsync(new AlbumQuery(visible) { Genre = "ROCK", Sort = AlbumSort.DateAdded }, Cancel);
        var (appearsOn, _) = await queries.ListAlbumsAsync(new AlbumQuery(visible) { AppearsOnArtistId = seen.Conductor }, Cancel);
        var detail = await queries.GetAlbumAsync(seen.Album, visible, Cancel);
        var hiddenDetail = await queries.GetAlbumAsync(hidden.Album, visible, Cancel);
        var tracks = await queries.GetTracksAsync([seen.Second, hidden.First, seen.First, seen.Second], visible, Cancel);
        var genres = await queries.ListGenresAsync(visible, Cancel);
        var artist = await queries.GetArtistAsync(seen.AlbumArtist, visible, Cancel);
        var hiddenArtist = await queries.GetArtistAsync(hidden.AlbumArtist, visible, Cancel);
        var (none, noneTotal) = await queries.ListAlbumsAsync(new AlbumQuery([]), Cancel);
        var artistItems = await catalog.FindItemIdsByArtistsAsync(account.Profiles[0].Id, [seen.AlbumArtist, seen.Conductor, hidden.AlbumArtist], Cancel);

        // Assert
        (artistTotal, albumTotal, noneTotal).Should().Be((1, 2, 0));
        artistItems.Should().BeEquivalentTo([seen.Album, seen.First, seen.Second]);
        artists.Should().ContainSingle().Which.Should().Match<ArtistDto>(each => each.Name == "Čarobnjak" && each.AlbumCount == 1 && each.LibraryId == seen.LibraryId);
        searched.Select(each => each.Name).Should().Equal("Čarobnjak");
        byYear.Select(album => album.Year).Should().Equal(2001, 1999);
        byTitle.Should().ContainSingle().Which.Title.Should().Be("Zadnji");
        byGenre.Select(album => album.Title).Should().Equal("Prvi");
        appearsOn.Select(album => album.Title).Should().Equal("Prvi", "Zadnji");
        detail!.Album.Should().Match<AlbumDto>(album => album.TrackCount == 2 && album.DurationMs == 300_000);
        detail.Album.Genres.Should().Equal("Rock", "Pop");
        detail.Album.Artists.Should().Equal(new ArtistRefDto(seen.AlbumArtist, "Čarobnjak"));
        detail.Album.ExternalIds.Values.Should().ContainKey("musicbrainz.release");
        detail.Discs.Should().Equal(new DiscDto(2, "Bonus"));
        detail.Tracks.Select(track => (track.DiscNumber, track.Title, track.HasLyrics)).Should().Equal((1, "Jedan", true), (2, "Dva", false));
        hiddenDetail.Should().BeNull();
        tracks.Select(track => track.Title).Should().Equal("Dva", "Jedan", "Dva");
        tracks[1].Artists.Should().Equal(new TrackArtistDto(seen.AlbumArtist, "Čarobnjak", ArtistRole.Artist), new TrackArtistDto(seen.Conductor, "Dirigent", ArtistRole.Conductor));
        genres.Should().Equal(new GenreDto("jazz", 1), new GenreDto("Pop", 1), new GenreDto("Rock", 1));
        artist!.Name.Should().Be("Čarobnjak");
        hiddenArtist.Should().BeNull();
        none.Should().BeEmpty();
    }

    /// <summary>Verifies the recently played tracks of a profile, newest first and inside the given libraries.</summary>
    [Fact]
    public async Task ListRecentlyPlayedAsync_PlayedTracks_NewestFirst()
    {
        // Arrange
        var queries = await database.GetMusicAsync<IMusicQueries>(Cancel);
        var seen = await SeedAsync("Recent");
        var hidden = await SeedAsync("Hidden recent");
        var account = await SeedAccountAsync();
        var profileId = account.Profiles[0].Id;
        var states = await GetAsync<IPlaybackStateRepository>();
        await states.SaveAsync(PlaybackState.Create(profileId, seen.First, 1, lastPlayedAt: _added.AddHours(1)).Value, Cancel);
        await states.SaveAsync(PlaybackState.Create(profileId, seen.Second, 1, lastPlayedAt: _added.AddHours(2)).Value, Cancel);
        await states.SaveAsync(PlaybackState.Create(profileId, hidden.First, 1, lastPlayedAt: _added.AddHours(3)).Value, Cancel);

        // Act
        var recent = await queries.ListRecentlyPlayedAsync(profileId, [seen.LibraryId], 10, Cancel);

        // Assert
        recent.Select(track => track.Title).Should().Equal("Dva", "Jedan");
    }

    /// <summary>Verifies playlists (save, replace, counts of visible tracks, delete by its profile only) and the play queue round trip.</summary>
    [Fact]
    public async Task PlaylistsAndQueue_MixedVisibility_RoundTrip()
    {
        // Arrange
        var store = await database.GetMusicAsync<IPlaylistStore>(Cancel);
        var queries = await database.GetMusicAsync<IMusicQueries>(Cancel);
        var seen = await SeedAsync("Lists");
        var hidden = await SeedAsync("Hidden lists");
        var account = await SeedAccountAsync();
        var profileId = account.Profiles[0].Id;
        var playlist = Playlist.Create(Guid.CreateVersion7(), profileId, "Vožnja", [seen.First, hidden.First, seen.First], _added, _added)!;
        var queue = new PlayQueueState(profileId, [seen.Second, seen.First], 1, 61_000, _added);

        // Act
        await store.SavePlaylistAsync(playlist, Cancel);
        var stored = await store.GetPlaylistAsync(playlist.Id, Cancel);
        var listed = await queries.ListPlaylistsAsync(profileId, null, [seen.LibraryId], Cancel);
        var renamed = Playlist.Create(playlist.Id, profileId, "Noć", [seen.Second], _added, _added.AddHours(1))!;
        await store.SavePlaylistAsync(renamed, Cancel);
        var one = await queries.ListPlaylistsAsync(profileId, playlist.Id, [seen.LibraryId], Cancel);
        var deletedByOther = await store.DeletePlaylistAsync(playlist.Id, Guid.CreateVersion7(), Cancel);
        var deleted = await store.DeletePlaylistAsync(playlist.Id, profileId, Cancel);
        await store.SavePlayQueueAsync(queue, Cancel);
        var storedQueue = await store.GetPlayQueueAsync(profileId, Cancel);
        await store.SavePlayQueueAsync(queue with { TrackIds = [], CurrentPosition = 0, PositionMs = 0 }, Cancel);
        var emptied = await store.GetPlayQueueAsync(profileId, Cancel);

        // Assert
        stored.Should().BeEquivalentTo(playlist, options => options.WithStrictOrdering());
        listed.Should().ContainSingle().Which.Should().Match<PlaylistDto>(each => each.TrackCount == 2 && each.DurationMs == 200_000 && each.Name == "Vožnja");
        one.Should().ContainSingle().Which.Name.Should().Be("Noć");
        (deletedByOther, deleted).Should().Be((false, true));
        (await store.GetPlaylistAsync(playlist.Id, Cancel)).Should().BeNull();
        storedQueue.Should().BeEquivalentTo(queue, options => options.WithStrictOrdering());
        emptied!.TrackIds.Should().BeEmpty();
        (await store.GetPlayQueueAsync(Guid.CreateVersion7(), Cancel)).Should().BeNull();
    }

    // One library: two albums by "Čarobnjak" (one with a conducted track), genres, a named disc, lyrics on one track.
    private async Task<Seed> SeedAsync(string artistName)
    {
        var store = await database.GetMusicStoreAsync(Cancel);
        var items = await GetAsync<IMediaItemRepository>();
        var library = TestDataFactory.CreateLibrary(mediaType: MediaType.Music);
        (await (await GetAsync<ILibraryRepository>()).AddAsync(library, Cancel)).IsSuccess.Should().BeTrue();
        var rootId = library.Roots[0].Id;

        async Task<MediaItem> Item(ItemKind kind, string title, Guid? parent = null, int? year = null, long? duration = null, int? index = null, DateTimeOffset? added = null)
        {
            var externalIds = kind == ItemKind.Album ? ExternalIds.Create(new Dictionary<string, string> { ["musicbrainz.release"] = Guid.CreateVersion7().ToString() }).Value : null;
            var item = MediaItem.Create(
                Guid.CreateVersion7(), library.Id, kind, title, added ?? _added, parent, year: year, durationMs: duration, indexNumber: index, externalIds: externalIds,
                rootId: kind == ItemKind.Track ? rootId : null, path: kind == ItemKind.Track ? $"{Guid.NewGuid():N}.flac" : null).Value;
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
            return item;
        }

        var albumArtist = await store.EnsureArtistAsync(MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, new ArtistCredit(artistName == "Čarobnjak" ? "Čarobnjak" : artistName), _added), Cancel);
        var conductor = await store.EnsureArtistAsync(MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, new ArtistCredit("Dirigent"), _added), Cancel);
        var first = await Item(ItemKind.Album, "Prvi", year: 1999);
        var last = await Item(ItemKind.Album, "Zadnji", year: 2001, added: _added.AddDays(1));
        var one = await Item(ItemKind.Track, "Jedan", first.Id, 1999, 100_000, 1);
        var two = await Item(ItemKind.Track, "Dva", first.Id, 1999, 200_000, 1);
        var other = await Item(ItemKind.Track, "Tri", last.Id, 2001, 50_000, 1);
        await store.SaveAlbumAsync(new AlbumDetails(first.Id, library.Id, "first", artistName) { ArtistIds = [albumArtist.Id], Genres = ["Rock", "Pop"], Discs = [new MusicDisc(2, "Bonus")] }, Cancel);
        await store.SaveAlbumAsync(new AlbumDetails(last.Id, library.Id, "last", "Various Artists") { IsCompilation = true, Genres = ["jazz"] }, Cancel);
        await store.SaveTrackAsync(new TrackDetails(one.Id) { Artists = [new TrackArtist(albumArtist.Id, ArtistRole.Artist), new TrackArtist(conductor.Id, ArtistRole.Conductor)] }, Cancel);
        await store.SaveTrackAsync(new TrackDetails(two.Id, discNumber: 2) { Artists = [new TrackArtist(albumArtist.Id, ArtistRole.Artist)] }, Cancel);
        await store.SaveTrackAsync(new TrackDetails(other.Id) { Artists = [new TrackArtist(conductor.Id, ArtistRole.Conductor)] }, Cancel);
        await store.SaveLyricsAsync(TrackLyrics.FromText(one.Id, LyricsSource.Embedded, "La la", _added)!, Cancel);
        await store.SaveLyricsAsync(TrackLyrics.NotFound(two.Id, _added), Cancel);
        return new Seed(library.Id, albumArtist.Id, conductor.Id, first.Id, one.Id, two.Id);
    }

    private sealed record Seed(Guid LibraryId, Guid AlbumArtist, Guid Conductor, Guid Album, Guid First, Guid Second);
}
