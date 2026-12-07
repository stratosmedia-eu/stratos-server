// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Security.Claims;
using Stratos.Core.Auth;
using Stratos.Core.Ids;
using Stratos.Core.Items.Images;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Music;
using Stratos.MediaServer.Http;
using Stratos.MediaServer.Identity.Tokens;
using Stratos.MediaServer.Security;
using Stratos.Plugin.Music.Data;
using Stratos.Plugin.Music.Lyrics;
using Stratos.Plugin.Music.Model;
using Stratos.Plugin.Music.Queries;
using Stratos.Sdk;
using Stratos.Sdk.Music;
using Stratos.Sdk.Paging;

namespace Stratos.MediaServer.Endpoints;

/// <summary>
/// The native music API (MUS-07): artists, albums, tracks, genres, recently added and played, a profile's playlists and
/// play queue. Mapped only while the music plugin is enabled. Every read is limited to the music libraries the profile
/// may see (D-13); anything else is a 404. Tracks play through the item routes.
/// </summary>
internal static class MusicEndpoints
{
    private const int DefaultLimit = 20;

    /// <summary>Maps the music routes below <c>/api/v1/music</c>.</summary>
    /// <param name="api">The <c>/api/v1</c> group.</param>
    /// <returns>The music group.</returns>
    public static RouteGroupBuilder MapMusicEndpoints(this RouteGroupBuilder api)
    {
        var music = api.MapGroup("/music").WithTags("Music").RequireAuthorization(AuthPolicies.Viewer);

        music.MapGet("/artists", ListArtistsAsync)
            .Produces<PagedResult<ArtistDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List artists")
            .WithDescription("Query: libraryId (optional), q (part of the name), albumArtists (true: only artists with an album of their own), page, pageSize (up to 100). Ordered by sort name.");
        music.MapGet("/artists/{id:guid}", GetArtistAsync)
            .Produces<ArtistDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get an artist with their albums")
            .WithDescription("The artist, the albums that credit them as album artist, and the other albums they appear on (featured, composer, conductor…), newest first.");
        music.MapGet("/albums", ListAlbumsAsync)
            .Produces<PagedResult<AlbumDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List albums")
            .WithDescription("Query: libraryId, artistId, genre (all optional), sort (title, dateAdded, year; default title), order (asc or desc), page, pageSize (up to 100).");
        music.MapGet("/albums/latest", LatestAlbumsAsync)
            .Produces<IReadOnlyList<AlbumDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List the newest albums")
            .WithDescription("The recently added row of music. Query: libraryId (optional), limit (1 to 100, default 20).");
        music.MapGet("/albums/{id:guid}", GetAlbumAsync)
            .Produces<AlbumDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get an album with its tracks")
            .WithDescription("The album, its named discs, and its tracks in disc and track order.");
        music.MapGet("/tracks/recent", RecentTracksAsync)
            .Produces<IReadOnlyList<TrackDto>>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List the tracks played last")
            .WithDescription("The profile's recently played tracks, newest first. Query: limit (1 to 100, default 20).");
        music.MapGet("/tracks/{id:guid}", GetTrackAsync)
            .Produces<TrackDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get a track")
            .WithDescription("The track with its artists by role. Streams and progress are the item routes (/api/v1/items/{id}).");
        music.MapGet("/tracks/{id:guid}/lyrics", GetLyricsAsync)
            .Produces<LyricsDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get a track's lyrics")
            .WithDescription("Synced lines (time in ms) when known, and the plain words. 404 when the track has none.");
        music.MapGet("/genres", ListGenresAsync)
            .Produces<IReadOnlyList<GenreDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List genres")
            .WithDescription("The genres of the albums the profile may see, with album counts. Query: libraryId (optional).");

        music.MapGet("/playlists", ListPlaylistsAsync)
            .Produces<IReadOnlyList<PlaylistDto>>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("List the profile's playlists");
        music.MapPost("/playlists", CreatePlaylistAsync)
            .Produces<PlaylistDto>(StatusCodes.Status201Created)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Create a playlist")
            .WithDescription("Body: name (1 to 200 characters) and the first tracks in order. 201 with the playlist and its Location.");
        music.MapGet("/playlists/{id:guid}", GetPlaylistAsync)
            .Produces<PlaylistDetailDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Get a playlist with its tracks")
            .WithDescription("Tracks the profile may no longer see are left out.");
        music.MapPut("/playlists/{id:guid}", UpdatePlaylistAsync)
            .Produces<PlaylistDetailDto>(StatusCodes.Status200OK)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Replace a playlist's name and tracks")
            .WithDescription("Body: the name and every track in order (at most 10 000). Stored tracks the profile may no longer see are kept at the end.");
        music.MapDelete("/playlists/{id:guid}", DeletePlaylistAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Delete a playlist");

        music.MapGet("/queue", GetQueueAsync)
            .Produces<PlayQueueDto>(StatusCodes.Status200OK)
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .WithSummary("Get the profile's play queue")
            .WithDescription("What the profile was playing on any device: the tracks, the current one, and the position in it, to resume elsewhere.");
        music.MapPut("/queue", SaveQueueAsync)
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized)
            .ProducesProblem(StatusCodes.Status404NotFound)
            .WithSummary("Save the profile's play queue")
            .WithDescription("Body: trackIds in order (at most 10 000), currentIndex, positionMs. The last device to save wins.");
        return music;
    }

    private static async Task<IResult> ListArtistsAsync(
        ClaimsPrincipal user,
        ILibraryQueries libraries,
        IMusicQueries queries,
        CancellationToken cancellationToken,
        Guid? libraryId = null,
        string? q = null,
        bool albumArtists = false,
        int page = PageRequest.FirstPage,
        int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        if (CheckPage(request) is { } invalid)
        {
            return invalid;
        }

        if (await VisibleAsync(user, libraries, libraryId, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var (items, total) = await queries.ListArtistsAsync(
            new ArtistQuery(visible) { Search = q, AlbumArtistsOnly = albumArtists, Offset = (int)request.Offset, Limit = request.PageSize },
            cancellationToken);
        return Results.Ok(PagedResult.Create(items, request, total));
    }

    private static async Task<IResult> GetArtistAsync(Guid id, ClaimsPrincipal user, ILibraryQueries libraries, IMusicQueries queries, IItemImageStore images, CancellationToken cancellationToken)
    {
        if (await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (await queries.GetArtistAsync(id, visible, cancellationToken) is not { } artist)
        {
            return ProblemResult.From(MusicApiErrors.ArtistNotFound);
        }

        var newest = new AlbumQuery(visible) { Sort = AlbumSort.Year, Descending = true, Limit = PageRequest.MaxPageSize };
        var (albums, _) = await queries.ListAlbumsAsync(newest with { ArtistId = id }, cancellationToken);
        var (appearsOn, _) = await queries.ListAlbumsAsync(newest with { AppearsOnArtistId = id }, cancellationToken);
        var withImages = await WithImagesAsync([.. albums, .. appearsOn], images, cancellationToken);
        return Results.Ok(new ArtistDetailDto(artist, [.. withImages.Take(albums.Count)], [.. withImages.Skip(albums.Count)]));
    }

    private static async Task<IResult> ListAlbumsAsync(
        ClaimsPrincipal user,
        ILibraryQueries libraries,
        IMusicQueries queries,
        IItemImageStore images,
        CancellationToken cancellationToken,
        Guid? libraryId = null,
        Guid? artistId = null,
        string? genre = null,
        string? sort = null,
        string? order = null,
        int page = PageRequest.FirstPage,
        int pageSize = PageRequest.DefaultPageSize)
    {
        var request = new PageRequest(page, pageSize);
        var errors = new Dictionary<string, string[]>();
        if (CheckPage(request) is { } invalid)
        {
            return invalid;
        }

        var albumSort = sort?.ToUpperInvariant() switch
        {
            null or "TITLE" => AlbumSort.Title,
            "DATEADDED" => AlbumSort.DateAdded,
            "YEAR" => AlbumSort.Year,
            _ => (AlbumSort?)null,
        };
        if (albumSort is null)
        {
            errors["sort"] = ["sort is title, dateAdded, or year."];
        }

        if (order is not null and not "asc" and not "desc")
        {
            errors["order"] = ["order is asc or desc."];
        }

        if (errors.Count > 0)
        {
            return ProblemResult.Validation(errors);
        }

        if (await VisibleAsync(user, libraries, libraryId, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var (items, total) = await queries.ListAlbumsAsync(
            new AlbumQuery(visible)
            {
                ArtistId = artistId,
                Genre = genre,
                Sort = albumSort ?? AlbumSort.Title,
                Descending = order == "desc",
                Offset = (int)request.Offset,
                Limit = request.PageSize,
            },
            cancellationToken);
        return Results.Ok(PagedResult.Create(await WithImagesAsync(items, images, cancellationToken), request, total));
    }

    private static async Task<IResult> LatestAlbumsAsync(
        ClaimsPrincipal user,
        ILibraryQueries libraries,
        IMusicQueries queries,
        IItemImageStore images,
        CancellationToken cancellationToken,
        Guid? libraryId = null,
        int limit = DefaultLimit)
    {
        if (limit is < 1 or > PageRequest.MaxPageSize)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["limit"] = [$"limit is 1 to {PageRequest.MaxPageSize}."] });
        }

        if (await VisibleAsync(user, libraries, libraryId, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var (items, _) = await queries.ListAlbumsAsync(new AlbumQuery(visible) { Sort = AlbumSort.DateAdded, Descending = true, Limit = limit }, cancellationToken);
        return Results.Ok(await WithImagesAsync(items, images, cancellationToken));
    }

    private static async Task<IResult> GetAlbumAsync(Guid id, ClaimsPrincipal user, ILibraryQueries libraries, IMusicQueries queries, IItemImageStore images, CancellationToken cancellationToken)
    {
        if (await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (await queries.GetAlbumAsync(id, visible, cancellationToken) is not { } album)
        {
            return ProblemResult.From(MusicApiErrors.AlbumNotFound);
        }

        return Results.Ok(album with { Album = (await WithImagesAsync([album.Album], images, cancellationToken))[0] });
    }

    private static async Task<IResult> GetTrackAsync(Guid id, ClaimsPrincipal user, ILibraryQueries libraries, IMusicQueries queries, CancellationToken cancellationToken)
    {
        if (await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var tracks = await queries.GetTracksAsync([id], visible, cancellationToken);
        return tracks.Count == 0 ? ProblemResult.From(MusicApiErrors.TrackNotFound) : Results.Ok(tracks[0]);
    }

    private static async Task<IResult> GetLyricsAsync(Guid id, ClaimsPrincipal user, ILibraryQueries libraries, IMusicQueries queries, IMusicStore store, CancellationToken cancellationToken)
    {
        if (await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if ((await queries.GetTracksAsync([id], visible, cancellationToken)).Count == 0)
        {
            return ProblemResult.From(MusicApiErrors.TrackNotFound);
        }

        var lyrics = await store.GetLyricsAsync(id, cancellationToken);
        if (lyrics is null or { Source: LyricsSource.None })
        {
            return ProblemResult.From(MusicApiErrors.LyricsNotFound);
        }

        return Results.Ok(new LyricsDto(
            Core.Database.EnumText.ToText(lyrics.Source),
            [.. lyrics.Lines.Select(line => new LyricsLineDto(line.TimeMs, line.Text))],
            lyrics.IsInstrumental) { Plain = lyrics.Plain });
    }

    private static async Task<IResult> ListGenresAsync(ClaimsPrincipal user, ILibraryQueries libraries, IMusicQueries queries, CancellationToken cancellationToken, Guid? libraryId = null)
    {
        if (await VisibleAsync(user, libraries, libraryId, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return Results.Ok(await queries.ListGenresAsync(visible, cancellationToken));
    }

    private static async Task<IResult> RecentTracksAsync(ClaimsPrincipal user, ILibraryQueries libraries, IMusicQueries queries, CancellationToken cancellationToken, int limit = DefaultLimit)
    {
        if (limit is < 1 or > PageRequest.MaxPageSize)
        {
            return ProblemResult.Validation(new Dictionary<string, string[]> { ["limit"] = [$"limit is 1 to {PageRequest.MaxPageSize}."] });
        }

        if (!TryReadProfile(user, out var profileId) || await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return Results.Ok(await queries.ListRecentlyPlayedAsync(profileId, visible, limit, cancellationToken));
    }

    private static async Task<IResult> ListPlaylistsAsync(ClaimsPrincipal user, ILibraryQueries libraries, IMusicQueries queries, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId) || await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return Results.Ok(await queries.ListPlaylistsAsync(profileId, null, visible, cancellationToken));
    }

    private static async Task<IResult> GetPlaylistAsync(Guid id, ClaimsPrincipal user, ILibraryQueries libraries, IMusicQueries queries, IPlaylistStore store, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId) || await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (await store.GetPlaylistAsync(id, cancellationToken) is not { } playlist || playlist.ProfileId != profileId)
        {
            return ProblemResult.From(MusicApiErrors.PlaylistNotFound);
        }

        return Results.Ok(await DetailAsync(playlist, visible, queries, cancellationToken));
    }

    private static async Task<IResult> CreatePlaylistAsync(
        CreatePlaylistRequest body,
        ClaimsPrincipal user,
        ILibraryQueries libraries,
        IMusicQueries queries,
        IPlaylistStore store,
        IIdGenerator ids,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId) || await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var trackIds = body.TrackIds ?? [];
        var now = time.GetUtcNow();
        if (Playlist.Create(ids.NewId(), profileId, body.Name, trackIds, now, now) is not { } playlist)
        {
            return PlaylistInvalid();
        }

        if (!await AllVisibleAsync(trackIds, visible, queries, cancellationToken))
        {
            return ProblemResult.From(MusicApiErrors.TracksUnknown);
        }

        await store.SavePlaylistAsync(playlist, cancellationToken);
        return Results.Created($"{ApiEndpoints.V1Prefix}/music/playlists/{playlist.Id}", (await DetailAsync(playlist, visible, queries, cancellationToken)).Playlist);
    }

    private static async Task<IResult> UpdatePlaylistAsync(
        Guid id,
        UpdatePlaylistRequest body,
        ClaimsPrincipal user,
        ILibraryQueries libraries,
        IMusicQueries queries,
        IPlaylistStore store,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId) || await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (await store.GetPlaylistAsync(id, cancellationToken) is not { } stored || stored.ProfileId != profileId)
        {
            return ProblemResult.From(MusicApiErrors.PlaylistNotFound);
        }

        // The client sees only visible tracks; the ones it cannot see stay, at the end, so a narrowed access loses nothing.
        var visibleStored = (await queries.GetTracksAsync(stored.TrackIds, visible, cancellationToken)).Select(track => track.Id).ToHashSet();
        var hidden = stored.TrackIds.Where(trackId => !visibleStored.Contains(trackId));
        var trackIds = body.TrackIds ?? [];
        if (Playlist.Create(stored.Id, profileId, body.Name, [.. trackIds, .. hidden], stored.DateCreated, time.GetUtcNow()) is not { } playlist)
        {
            return PlaylistInvalid();
        }

        if (!await AllVisibleAsync(trackIds, visible, queries, cancellationToken))
        {
            return ProblemResult.From(MusicApiErrors.TracksUnknown);
        }

        await store.SavePlaylistAsync(playlist, cancellationToken);
        return Results.Ok(await DetailAsync(playlist, visible, queries, cancellationToken));
    }

    private static async Task<IResult> DeletePlaylistAsync(Guid id, ClaimsPrincipal user, IPlaylistStore store, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId))
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        return await store.DeletePlaylistAsync(id, profileId, cancellationToken) ? Results.NoContent() : ProblemResult.From(MusicApiErrors.PlaylistNotFound);
    }

    private static async Task<IResult> GetQueueAsync(ClaimsPrincipal user, ILibraryQueries libraries, IMusicQueries queries, IPlaylistStore store, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId) || await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        if (await store.GetPlayQueueAsync(profileId, cancellationToken) is not { } queue)
        {
            return Results.Ok(new PlayQueueDto([], 0, 0));
        }

        // The current track keeps its place among the visible ones; a hidden current track starts the queue at its next visible one.
        var tracks = await queries.GetTracksAsync(queue.TrackIds, visible, cancellationToken);
        var visibleIds = tracks.Select(track => track.Id).ToHashSet();
        var before = queue.TrackIds.Take(queue.CurrentPosition).Count(visibleIds.Contains);
        var currentVisible = queue.TrackIds.Count > queue.CurrentPosition && visibleIds.Contains(queue.TrackIds[queue.CurrentPosition]);
        var index = tracks.Count == 0 ? 0 : Math.Min(before, tracks.Count - 1);
        return Results.Ok(new PlayQueueDto(tracks, index, currentVisible ? queue.PositionMs : 0) { UpdatedAt = queue.UpdatedAt });
    }

    private static async Task<IResult> SaveQueueAsync(
        SavePlayQueueRequest body,
        ClaimsPrincipal user,
        ILibraryQueries libraries,
        IMusicQueries queries,
        IPlaylistStore store,
        TimeProvider time,
        CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId) || await VisibleAsync(user, libraries, null, cancellationToken) is not { } visible)
        {
            return ProblemResult.From(AuthErrors.InvalidToken);
        }

        var queue = new PlayQueueState(profileId, body.TrackIds ?? [], body.CurrentIndex, body.PositionMs, time.GetUtcNow());
        if (!queue.IsValid())
        {
            return ProblemResult.Validation(new Dictionary<string, string[]>
            {
                ["queue"] = [$"At most {PlayQueueState.MaxTracks} tracks; currentIndex is a position in trackIds (0 for an empty queue); positionMs is not negative."],
            });
        }

        if (!await AllVisibleAsync(queue.TrackIds, visible, queries, cancellationToken))
        {
            return ProblemResult.From(MusicApiErrors.TracksUnknown);
        }

        await store.SavePlayQueueAsync(queue, cancellationToken);
        return Results.NoContent();
    }

    private static async Task<PlaylistDetailDto> DetailAsync(Playlist playlist, IReadOnlyCollection<Guid> visible, IMusicQueries queries, CancellationToken cancellationToken)
    {
        var tracks = await queries.GetTracksAsync(playlist.TrackIds, visible, cancellationToken);
        var summary = new PlaylistDto(playlist.Id, playlist.Name, tracks.Count, tracks.Sum(track => track.DurationMs ?? 0), playlist.DateCreated, playlist.DateModified);
        return new PlaylistDetailDto(summary, tracks);
    }

    private static async Task<bool> AllVisibleAsync(IReadOnlyList<Guid> trackIds, IReadOnlyCollection<Guid> visible, IMusicQueries queries, CancellationToken cancellationToken)
    {
        var distinct = trackIds.Distinct().ToArray();
        return distinct.Length == 0 || (await queries.GetTracksAsync(distinct, visible, cancellationToken)).Count == distinct.Length;
    }

    private static ProblemResult PlaylistInvalid() => ProblemResult.Validation(new Dictionary<string, string[]>
    {
        ["name"] = [$"A playlist has a name of 1 to {Playlist.MaxNameLength} characters and at most {Playlist.MaxTracks} tracks."],
    });

    private static async Task<IReadOnlyList<AlbumDto>> WithImagesAsync(IReadOnlyList<AlbumDto> albums, IItemImageStore images, CancellationToken cancellationToken)
    {
        if (albums.Count == 0)
        {
            return albums;
        }

        var byItem = (await images.ListAsync([.. albums.Select(album => album.Id).Distinct()], cancellationToken)).ToLookup(image => image.ItemId);
        return [.. albums.Select(album => album with { Images = ImageEndpoints.WithPlaceholder(album.Id, ItemKind.Album, [.. byItem[album.Id].Where(image => image.Position == 0).Select(ImageEndpoints.ToDto)]) })];
    }

    // The music libraries the profile may see, or the one asked for when it may see it (none when not); null without a profile.
    private static async Task<IReadOnlyCollection<Guid>?> VisibleAsync(ClaimsPrincipal user, ILibraryQueries libraries, Guid? libraryId, CancellationToken cancellationToken)
    {
        if (!TryReadProfile(user, out var profileId))
        {
            return null;
        }

        var music = (await libraries.ListVisibleAsync(profileId, cancellationToken))
            .Where(library => library.MediaType == MediaType.Music)
            .Select(library => library.Id);
        return [.. libraryId is { } only ? music.Where(id => id == only) : music];
    }

    private static ProblemResult? CheckPage(PageRequest request) =>
        request.IsValid
            ? null
            : ProblemResult.Validation(new Dictionary<string, string[]> { ["page"] = [$"page is 1 or more; pageSize is 1 to {PageRequest.MaxPageSize}."] });


    private static bool TryReadProfile(ClaimsPrincipal user, out Guid profileId) =>
        Guid.TryParse(user.FindFirstValue(StratosClaims.Profile), out profileId);
}
