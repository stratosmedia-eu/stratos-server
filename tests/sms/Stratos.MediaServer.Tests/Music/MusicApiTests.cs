// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using Microsoft.Extensions.DependencyInjection;
using Stratos.Core.Accounts.Commands;
using Stratos.Core.Items;
using Stratos.Core.Playback;
using Stratos.MediaServer.Tests.Auth;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Lyrics;
using Stratos.Plugin.Music.Model;
using Stratos.Sdk;
using Stratos.Sdk.Auth;
using Stratos.Sdk.Libraries;
using Stratos.Sdk.Music;
using Stratos.Sdk.Paging;
using Stratos.Sdk.Serialization;

namespace Stratos.MediaServer.Tests.Music;

/// <summary>
/// Integration tests of the music API (MUS-07) on the real host (SQLite): browsing, lyrics, playlists, the play queue, and
/// the visibility filter (D-13) on every route.
/// </summary>
public sealed class MusicApiTests : IAsyncLifetime
{
    private const string GuestEmail = "guest@example.test";
    private const string GuestPassword = "Plava-Kruska-2026!";
    private static readonly DateTimeOffset _added = new(2026, 10, 17, 9, 0, 0, TimeSpan.Zero);
    private readonly List<string> _folders = [];
    private TestHost? _host;
    private RunningHost? _running;
    private TokenResponse? _admin;

    private static CancellationToken Cancel => TestContext.Current.CancellationToken;

    private RunningHost Running => _running ?? throw new InvalidOperationException("Not started.");

    /// <inheritdoc/>
    public async ValueTask InitializeAsync()
    {
        _host = TestHost.Create();
        _running = await _host.StartAsync(cancellationToken: Cancel);
        _admin = await _running.SignInAsAdminAsync(Cancel);
    }

    /// <inheritdoc/>
    public async ValueTask DisposeAsync()
    {
        if (_running is not null)
        {
            await _running.DisposeAsync();
        }

        _host?.Dispose();
        foreach (var folder in _folders.Where(Directory.Exists))
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    /// <summary>Verifies artists, albums (filters, order, latest), album detail with discs and tracks, a track, genres, and lyrics.</summary>
    [Fact]
    public async Task Browse_SeededLibrary_ReturnsArtistsAlbumsTracksGenresAndLyrics()
    {
        // Arrange
        var world = await SeedAsync("Glazba");

        // Act
        var artists = await GetAsync<PagedResult<ArtistDto>>("/api/v1/music/artists?albumArtists=true");
        var searched = await GetAsync<PagedResult<ArtistDto>>("/api/v1/music/artists?q=PINK");
        var albums = await GetAsync<PagedResult<AlbumDto>>("/api/v1/music/albums?sort=year&order=desc");
        var rock = await GetAsync<PagedResult<AlbumDto>>("/api/v1/music/albums?genre=rock");
        var byArtist = await GetAsync<PagedResult<AlbumDto>>($"/api/v1/music/albums?artistId={world.Floyd}");
        var latest = await GetAsync<AlbumDto[]>("/api/v1/music/albums/latest?limit=1");
        var wall = await GetAsync<AlbumDetailDto>($"/api/v1/music/albums/{world.Wall}");
        var track = await GetAsync<TrackDto>($"/api/v1/music/tracks/{world.HeyYou}");
        var genres = await GetAsync<GenreDto[]>("/api/v1/music/genres");
        var lyrics = await GetAsync<LyricsDto>($"/api/v1/music/tracks/{world.HeyYou}/lyrics");
        using var noLyrics = await Running.Client.GetAsync($"/api/v1/music/tracks/{world.InTheFlesh}/lyrics", Cancel);
        var floyd = await GetAsync<ArtistDetailDto>($"/api/v1/music/artists/{world.Floyd}");
        var karajan = await GetAsync<ArtistDetailDto>($"/api/v1/music/artists/{world.Karajan}");

        // Assert
        artists.Items.Select(artist => artist.Name).Should().Equal("Berliner Philharmoniker", "Pink Floyd");
        searched.Items.Should().ContainSingle().Which.AlbumCount.Should().Be(1);
        albums.Items.Select(album => album.Title).Should().Equal("The Wall", "Symphonie Nr. 9");
        rock.Items.Select(album => album.Title).Should().Equal("The Wall");
        byArtist.Items.Should().ContainSingle().Which.Artists.Should().Equal(new ArtistRefDto(world.Floyd, "Pink Floyd"));
        latest.Should().ContainSingle().Which.Title.Should().Be("Symphonie Nr. 9");
        wall.Album.TrackCount.Should().Be(2);
        wall.Album.DurationMs.Should().Be(400_000);
        wall.Album.Genres.Should().Equal("Rock");
        wall.Discs.Should().Equal(new DiscDto(2, "Live"));
        wall.Tracks.Select(each => (each.DiscNumber, each.TrackNumber, each.Title)).Should().Equal((1, 1, "In the Flesh?"), (2, 1, "Hey You"));
        track.Artists.Should().Equal(new TrackArtistDto(world.Floyd, "Pink Floyd", ArtistRole.Artist));
        track.HasLyrics.Should().BeTrue();
        genres.Should().Equal(new GenreDto("Classical", 1), new GenreDto("Rock", 1));
        lyrics.Lines.Should().Equal(new LyricsLineDto(1_500, "Hey you"));
        lyrics.Plain.Should().Be("Hey you");
        lyrics.Source.Should().Be("sidecar");
        noLyrics.StatusCode.Should().Be(HttpStatusCode.NotFound);
        floyd.Albums.Select(album => album.Title).Should().Equal("The Wall");
        karajan.Albums.Should().BeEmpty();
        karajan.AppearsOn.Select(album => album.Title).Should().Equal("Symphonie Nr. 9");
    }

    /// <summary>Verifies the recently played row of a profile.</summary>
    [Fact]
    public async Task RecentTracks_PlayedTracks_NewestFirst()
    {
        // Arrange
        var world = await SeedAsync("Glazba");
        await using (var scope = Running.App.Services.CreateAsyncScope())
        {
            var states = scope.ServiceProvider.GetRequiredService<IPlaybackStateRepository>();
            var profileId = _admin!.ProfileId!.Value;
            await states.SaveAsync(PlaybackState.Create(profileId, world.InTheFlesh, 10, lastPlayedAt: _added.AddHours(1)).Value, Cancel);
            await states.SaveAsync(PlaybackState.Create(profileId, world.HeyYou, 10, lastPlayedAt: _added.AddHours(2)).Value, Cancel);
        }

        // Act
        var recent = await GetAsync<TrackDto[]>("/api/v1/music/tracks/recent?limit=5");

        // Assert
        recent.Select(track => track.Title).Should().Equal("Hey You", "In the Flesh?");
    }

    /// <summary>Verifies a playlist's life: create, read, replace, list, delete; another profile's or an unknown track is refused.</summary>
    [Fact]
    public async Task Playlists_CreateReadReplaceDelete_Work()
    {
        // Arrange
        var world = await SeedAsync("Glazba");

        // Act
        using var created = await Running.Client.PostAsJsonAsync("/api/v1/music/playlists", new CreatePlaylistRequest(" Za vožnju ", [world.HeyYou, world.InTheFlesh, world.HeyYou]), StratosJson.Options, Cancel);
        var playlist = (await created.Content.ReadFromJsonAsync<PlaylistDto>(StratosJson.Options, Cancel))!;
        var detail = await GetAsync<PlaylistDetailDto>($"/api/v1/music/playlists/{playlist.Id}");
        using var replaced = await Running.Client.PutAsJsonAsync($"/api/v1/music/playlists/{playlist.Id}", new UpdatePlaylistRequest("Night", [world.Movement]), StratosJson.Options, Cancel);
        var list = await GetAsync<PlaylistDto[]>("/api/v1/music/playlists");
        using var unknownTrack = await Running.Client.PostAsJsonAsync("/api/v1/music/playlists", new CreatePlaylistRequest("X", [Guid.CreateVersion7()]), StratosJson.Options, Cancel);
        using var emptyName = await Running.Client.PostAsJsonAsync("/api/v1/music/playlists", new CreatePlaylistRequest("  ", []), StratosJson.Options, Cancel);
        using var deleted = await Running.Client.DeleteAsync($"/api/v1/music/playlists/{playlist.Id}", Cancel);
        using var gone = await Running.Client.GetAsync($"/api/v1/music/playlists/{playlist.Id}", Cancel);

        // Assert
        created.StatusCode.Should().Be(HttpStatusCode.Created);
        created.Headers.Location!.ToString().Should().Be($"/api/v1/music/playlists/{playlist.Id}");
        (playlist.Name, playlist.TrackCount, playlist.DurationMs).Should().Be(("Za vožnju", 3, 600_000));
        detail.Tracks.Select(track => track.Title).Should().Equal("Hey You", "In the Flesh?", "Hey You");
        replaced.StatusCode.Should().Be(HttpStatusCode.OK);
        list.Should().ContainSingle().Which.Should().Match<PlaylistDto>(each => each.Name == "Night" && each.TrackCount == 1);
        unknownTrack.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        emptyName.StatusCode.Should().Be(HttpStatusCode.BadRequest);
        deleted.StatusCode.Should().Be(HttpStatusCode.NoContent);
        gone.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    /// <summary>Verifies that the play queue saved on one device is read back on another device of the same profile.</summary>
    [Fact]
    public async Task Queue_SavedOnOneDevice_ResumesOnAnother()
    {
        // Arrange
        var world = await SeedAsync("Glazba");
        using var otherDevice = Running.NewClient();
        otherDevice.DefaultRequestHeaders.Authorization = Running.Client.DefaultRequestHeaders.Authorization;
        var empty = await GetAsync<PlayQueueDto>("/api/v1/music/queue");

        // Act
        using var saved = await Running.Client.PutAsJsonAsync("/api/v1/music/queue", new SavePlayQueueRequest([world.InTheFlesh, world.HeyYou], 1, 42_000), StratosJson.Options, Cancel);
        var resumed = await otherDevice.GetFromJsonAsync<PlayQueueDto>("/api/v1/music/queue", StratosJson.Options, Cancel);
        using var invalid = await Running.Client.PutAsJsonAsync("/api/v1/music/queue", new SavePlayQueueRequest([world.HeyYou], 3, 0), StratosJson.Options, Cancel);

        // Assert
        empty.Tracks.Should().BeEmpty();
        empty.UpdatedAt.Should().BeNull();
        saved.StatusCode.Should().Be(HttpStatusCode.NoContent);
        resumed!.Tracks.Select(track => track.Title).Should().Equal("In the Flesh?", "Hey You");
        (resumed.CurrentIndex, resumed.PositionMs).Should().Be((1, 42_000));
        resumed.UpdatedAt.Should().NotBeNull();
        invalid.StatusCode.Should().Be(HttpStatusCode.BadRequest);
    }

    /// <summary>Verifies the visibility filter (D-13): a profile without access sees no artist, album, track, genre, lyrics, or queue track; one with access to one library sees only that one.</summary>
    [Fact]
    public async Task EveryRoute_ProfileWithoutAccess_SeesNothing()
    {
        // Arrange
        var world = await SeedAsync("Glazba");
        var other = await SeedAsync("Druga glazba");
        var (guest, guestAccountId) = await GuestAsync();
        using var playlist = await Running.Client.PostAsJsonAsync("/api/v1/music/playlists", new CreatePlaylistRequest("Admin's", [world.HeyYou]), StratosJson.Options, Cancel);
        var adminPlaylist = (await playlist.Content.ReadFromJsonAsync<PlaylistDto>(StratosJson.Options, Cancel))!;

        // Act
        var artists = await guest.GetFromJsonAsync<PagedResult<ArtistDto>>("/api/v1/music/artists", StratosJson.Options, Cancel);
        var albums = await guest.GetFromJsonAsync<PagedResult<AlbumDto>>("/api/v1/music/albums", StratosJson.Options, Cancel);
        var genres = await guest.GetFromJsonAsync<GenreDto[]>("/api/v1/music/genres", StratosJson.Options, Cancel);
        using var album = await guest.GetAsync($"/api/v1/music/albums/{world.Wall}", Cancel);
        using var artist = await guest.GetAsync($"/api/v1/music/artists/{world.Floyd}", Cancel);
        using var track = await guest.GetAsync($"/api/v1/music/tracks/{world.HeyYou}", Cancel);
        using var lyrics = await guest.GetAsync($"/api/v1/music/tracks/{world.HeyYou}/lyrics", Cancel);
        using var queue = await guest.PutAsJsonAsync("/api/v1/music/queue", new SavePlayQueueRequest([world.HeyYou], 0, 0), StratosJson.Options, Cancel);
        using var othersPlaylist = await guest.GetAsync($"/api/v1/music/playlists/{adminPlaylist.Id}", Cancel);
        await using (var scope = Running.App.Services.CreateAsyncScope())
        {
            (await scope.ServiceProvider.GetRequiredService<SetLibraryAccessHandler>().HandleAsync(guestAccountId, new SetLibraryAccessRequest(false, [other.LibraryId]), Cancel)).IsSuccess.Should().BeTrue();
        }

        var oneLibrary = await guest.GetFromJsonAsync<PagedResult<AlbumDto>>("/api/v1/music/albums", StratosJson.Options, Cancel);
        var adminLibraryFilter = await GetAsync<PagedResult<AlbumDto>>($"/api/v1/music/albums?libraryId={other.LibraryId}");

        // Assert
        (artists!.TotalItems, albums!.TotalItems, genres!.Length).Should().Be((0, 0, 0));
        new[] { album.StatusCode, artist.StatusCode, track.StatusCode, lyrics.StatusCode, othersPlaylist.StatusCode }.Should().OnlyContain(status => status == HttpStatusCode.NotFound);
        queue.StatusCode.Should().Be(HttpStatusCode.UnprocessableEntity);
        oneLibrary!.Items.Should().OnlyContain(each => each.LibraryId == other.LibraryId).And.HaveCount(2);
        adminLibraryFilter.Items.Should().OnlyContain(each => each.LibraryId == other.LibraryId);
    }

    private async Task<T> GetAsync<T>(string url)
    {
        using var response = await Running.Client.GetAsync(url, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK, url);
        return (await response.Content.ReadFromJsonAsync<T>(StratosJson.Options, Cancel))!;
    }

    // Two albums: The Wall (Pink Floyd, two discs, lyrics on one track) and a symphony (classical roles, no album artist link to Karajan).
    private async Task<World> SeedAsync(string name)
    {
        var folder = Path.Combine(Path.GetTempPath(), $"stratos-music-api-{Guid.NewGuid():N}");
        Directory.CreateDirectory(folder);
        _folders.Add(folder);
        using var created = await Running.Client.PostAsJsonAsync(
            "/api/v1/libraries",
            new CreateLibraryRequest(name, MediaType.Music, [new LibraryRootDto(StorageKind.Local, folder)]),
            StratosJson.Options,
            Cancel);
        var library = (await created.Content.ReadFromJsonAsync<LibraryDto>(StratosJson.Options, Cancel))!;
        var rootId = library.Roots![0].Id!.Value;

        await using var scope = Running.App.Services.CreateAsyncScope();
        var items = scope.ServiceProvider.GetRequiredService<IMediaItemRepository>();
        var store = scope.ServiceProvider.GetRequiredService<IMusicStore>();
        async Task<MediaItem> Item(ItemKind kind, string title, Guid? parent = null, int? index = null, int? year = null, long? duration = null, DateTimeOffset? added = null)
        {
            var item = MediaItem.Create(
                Guid.CreateVersion7(), library.Id, kind, title, added ?? _added, parent, year: year, indexNumber: index, durationMs: duration,
                rootId: kind == ItemKind.Track ? rootId : null, path: kind == ItemKind.Track ? $"{Guid.NewGuid():N}.flac" : null).Value;
            (await items.AddAsync(item, Cancel)).IsSuccess.Should().BeTrue();
            return item;
        }

        async Task<MusicArtist> Artist(string artistName) =>
            await store.EnsureArtistAsync(MusicArtist.FromCredit(Guid.CreateVersion7(), library.Id, new ArtistCredit(artistName), _added), Cancel);

        var floyd = await Artist("Pink Floyd");
        var karajan = await Artist("Herbert von Karajan");
        var berliner = await Artist("Berliner Philharmoniker");
        var wall = await Item(ItemKind.Album, "The Wall", year: 1979);
        var inTheFlesh = await Item(ItemKind.Track, "In the Flesh?", wall.Id, 1, 1979, 200_000);
        var heyYou = await Item(ItemKind.Track, "Hey You", wall.Id, 1, 1979, 200_000);
        var symphony = await Item(ItemKind.Album, "Symphonie Nr. 9", year: 1963, added: _added.AddDays(1));
        var movement = await Item(ItemKind.Track, "IV. Presto", symphony.Id, 4, 1963, 1_000_000);
        await store.SaveAlbumAsync(new AlbumDetails(wall.Id, library.Id, "wall", "Pink Floyd") { ArtistIds = [floyd.Id], Genres = ["Rock"], Discs = [new MusicDisc(2, "Live")] }, Cancel);
        await store.SaveAlbumAsync(new AlbumDetails(symphony.Id, library.Id, "nine", "Berliner Philharmoniker") { ArtistIds = [berliner.Id], Genres = ["Classical"] }, Cancel);
        await store.SaveTrackAsync(new TrackDetails(inTheFlesh.Id) { Artists = [new TrackArtist(floyd.Id, ArtistRole.Artist)] }, Cancel);
        await store.SaveTrackAsync(new TrackDetails(heyYou.Id, discNumber: 2) { Artists = [new TrackArtist(floyd.Id, ArtistRole.Artist)] }, Cancel);
        await store.SaveTrackAsync(new TrackDetails(movement.Id) { Artists = [new TrackArtist(berliner.Id, ArtistRole.Artist), new TrackArtist(karajan.Id, ArtistRole.Conductor)] }, Cancel);
        await store.SaveLyricsAsync(TrackLyrics.FromText(heyYou.Id, LyricsSource.Sidecar, "[00:01.50]Hey you", _added)!, Cancel);
        return new World(library.Id, floyd.Id, karajan.Id, wall.Id, inTheFlesh.Id, heyYou.Id, movement.Id);
    }

    private async Task<(HttpClient Client, Guid AccountId)> GuestAsync()
    {
        Guid accountId;
        await using (var scope = Running.App.Services.CreateAsyncScope())
        {
            var created = await scope.ServiceProvider.GetRequiredService<CreateAccountHandler>().HandleAsync(new CreateAccountRequest(GuestEmail, GuestPassword, "Gost"), Cancel);
            created.IsSuccess.Should().BeTrue();
            accountId = created.Value;
        }

        var guest = Running.NewClient();
        var login = new SignInRequest(GuestEmail, GuestPassword, new DeviceInfoDto(Guid.CreateVersion7(), "Phone", "SMP", "1.0"));
        using var response = await guest.PostAsJsonAsync("/api/v1/auth/sign-in", login, StratosJson.Options, Cancel);
        response.StatusCode.Should().Be(HttpStatusCode.OK);
        var tokens = (await response.Content.ReadFromJsonAsync<TokenResponse>(StratosJson.Options, Cancel))!;
        guest.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", tokens.AccessToken);
        return (guest, accountId);
    }

    private sealed record World(Guid LibraryId, Guid Floyd, Guid Karajan, Guid Wall, Guid InTheFlesh, Guid HeyYou, Guid Movement);
}
