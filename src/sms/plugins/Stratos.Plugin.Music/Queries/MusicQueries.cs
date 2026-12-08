// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Core.Items;
using Stratos.Core.Libraries.Queries;
using Stratos.Core.Music;
using Stratos.Sdk.Items;
using Stratos.Sdk.Music;
using Stratos.Sdk;
using System.Globalization;

namespace Stratos.Plugin.Music.Queries;

/// <summary>The music API's reads on either database: shared Dapper calls, statements from <see cref="MusicQuerySql"/>.</summary>
/// <param name="db">Opens connections.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
/// <param name="libraries">Reads the libraries a profile may see.</param>
internal sealed class MusicQueries(IDbConnectionFactory db, MusicQuerySql sql, ILibraryQueries libraries) : IMusicQueries, IMusicCatalogQueries
{
    /// <inheritdoc/>
    public async Task<(IReadOnlyList<ArtistDto> Items, int Total)> ListArtistsAsync(ArtistQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.LibraryIds.Count == 0)
        {
            return ([], 0);
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = (await connection.QueryAsync<ArtistRow>(new CommandDefinition(sql.SelectArtists, new
        {
            LibraryIds = sql.IdList(query.LibraryIds),
            Search = string.IsNullOrWhiteSpace(query.Search) ? null : query.Search.Trim(),
            query.AlbumArtistsOnly,
            query.Offset,
            query.Limit,
        }, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        return ([.. rows.Select(row => row.ToDto())], rows.Length == 0 ? 0 : (int)rows[0].Total);
    }

    /// <inheritdoc/>
    public async Task<ArtistDto?> GetArtistAsync(Guid artistId, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);
        if (libraryIds.Count == 0)
        {
            return null;
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<ArtistRow>(new CommandDefinition(
            sql.SelectArtist, new { Id = artistId, LibraryIds = sql.IdList(libraryIds) }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToDto();
    }

    /// <inheritdoc/>
    public async Task<(IReadOnlyList<AlbumDto> Items, int Total)> ListAlbumsAsync(AlbumQuery query, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (query.LibraryIds.Count == 0)
        {
            return ([], 0);
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var order = string.Format(CultureInfo.InvariantCulture, sql.AlbumOrder[query.Sort], query.Descending ? "DESC" : "ASC");
        var rows = (await connection.QueryAsync<AlbumRow>(new CommandDefinition(sql.SelectAlbums + "\n" + order + "\n" + sql.Page, new
        {
            LibraryIds = sql.IdList(query.LibraryIds),
            Id = (Guid?)null,
            query.ArtistId,
            query.AppearsOnArtistId,
            Genre = string.IsNullOrWhiteSpace(query.Genre) ? null : query.Genre.Trim(),
            query.Offset,
            query.Limit,
        }, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        var albums = await ToAlbumsAsync(connection, rows, cancellationToken).ConfigureAwait(false);
        return (albums, rows.Length == 0 ? 0 : (int)rows[0].Total);
    }

    /// <inheritdoc/>
    public async Task<AlbumDetailDto?> GetAlbumAsync(Guid albumId, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);
        if (libraryIds.Count == 0)
        {
            return null;
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var ids = sql.IdList(libraryIds);
        var row = await connection.QuerySingleOrDefaultAsync<AlbumRow>(new CommandDefinition(sql.SelectAlbums, new
        {
            LibraryIds = ids,
            Id = (Guid?)albumId,
            ArtistId = (Guid?)null,
            AppearsOnArtistId = (Guid?)null,
            Genre = (string?)null,
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var album = (await ToAlbumsAsync(connection, [row], cancellationToken).ConfigureAwait(false))[0];
        var discs = await connection.QueryAsync<DiscRow>(new CommandDefinition(sql.SelectDiscs, new { Id = albumId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var trackRows = (await connection.QueryAsync<TrackRow>(new CommandDefinition(
            sql.SelectAlbumTracks, new { Id = albumId, LibraryIds = ids }, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        var tracks = await ToTracksAsync(connection, trackRows, cancellationToken).ConfigureAwait(false);
        return new AlbumDetailDto(album, [.. discs.Select(disc => new DiscDto(disc.Number, disc.Subtitle))], tracks);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<Guid>> FindItemIdsByArtistsAsync(Guid profileId, IReadOnlyCollection<Guid> artistIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(artistIds);
        var visible = await libraries.ListVisibleAsync(profileId, cancellationToken).ConfigureAwait(false);
        var libraryIds = visible.Where(library => library.MediaType == MediaType.Music).Select(library => library.Id).ToArray();
        if (artistIds.Count == 0 || libraryIds.Length == 0)
        {
            return [];
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var ids = await connection.QueryAsync<Guid>(new CommandDefinition(sql.SelectItemIdsByArtists,
            new { LibraryIds = sql.IdList(libraryIds), ArtistIds = sql.IdList(artistIds) }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. ids];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TrackDto>> GetTracksAsync(IReadOnlyList<Guid> trackIds, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(trackIds);
        ArgumentNullException.ThrowIfNull(libraryIds);
        if (trackIds.Count == 0 || libraryIds.Count == 0)
        {
            return [];
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = (await connection.QueryAsync<TrackRow>(new CommandDefinition(sql.SelectTracks, new
        {
            Ids = sql.IdList([.. trackIds.Distinct()]),
            LibraryIds = sql.IdList(libraryIds),
        }, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        var byId = (await ToTracksAsync(connection, rows, cancellationToken).ConfigureAwait(false)).ToDictionary(track => track.Id);
        return [.. trackIds.Where(byId.ContainsKey).Select(id => byId[id])];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<GenreDto>> ListGenresAsync(IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);
        if (libraryIds.Count == 0)
        {
            return [];
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<GenreRow>(new CommandDefinition(
            sql.SelectGenreCounts, new { LibraryIds = sql.IdList(libraryIds) }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => new GenreDto(row.Name, (int)row.AlbumCount))];
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<TrackDto>> ListRecentlyPlayedAsync(Guid profileId, IReadOnlyCollection<Guid> libraryIds, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);
        if (libraryIds.Count == 0)
        {
            return [];
        }

        Guid[] ids;
        await using (var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false))
        {
            ids = [.. await connection.QueryAsync<Guid>(new CommandDefinition(
                sql.SelectRecentlyPlayed, new { ProfileId = profileId, LibraryIds = sql.IdList(libraryIds), Limit = limit }, cancellationToken: cancellationToken)).ConfigureAwait(false)];
        }

        return await GetTracksAsync(ids, libraryIds, cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PlaylistDto>> ListPlaylistsAsync(Guid profileId, Guid? playlistId, IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);

        // A profile without music libraries still has its playlists (empty for now): Guid.Empty matches no library.
        var rows = await connection.QueryAsync<PlaylistRow>(new CommandDefinition(sql.SelectPlaylists, new
        {
            ProfileId = profileId,
            Id = playlistId,
            LibraryIds = sql.IdList(libraryIds.Count == 0 ? [Guid.Empty] : libraryIds),
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => new PlaylistDto(row.Id, row.Name, (int)row.TrackCount, row.DurationMs, row.DateCreated, row.DateModified))];
    }

    private async Task<IReadOnlyList<AlbumDto>> ToAlbumsAsync(System.Data.Common.DbConnection connection, AlbumRow[] rows, CancellationToken cancellationToken)
    {
        if (rows.Length == 0)
        {
            return [];
        }

        var ids = sql.IdList([.. rows.Select(row => row.Id)]);
        var artists = (await connection.QueryAsync<AlbumArtistRow>(new CommandDefinition(sql.SelectAlbumArtists, new { Ids = ids }, cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(row => row.AlbumId);
        var genres = (await connection.QueryAsync<GenreOfRow>(new CommandDefinition(sql.SelectGenres, new { Ids = ids }, cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(row => row.ItemId);
        return [.. rows.Select(row => row.ToDto([.. artists[row.Id].Select(artist => new ArtistRefDto(artist.Id, artist.Name))], [.. genres[row.Id].Select(genre => genre.Name)]))];
    }

    private async Task<IReadOnlyList<TrackDto>> ToTracksAsync(System.Data.Common.DbConnection connection, TrackRow[] rows, CancellationToken cancellationToken)
    {
        if (rows.Length == 0)
        {
            return [];
        }

        var artists = (await connection.QueryAsync<TrackArtistRow>(new CommandDefinition(
            sql.SelectTrackArtists, new { Ids = sql.IdList([.. rows.Select(row => row.Id)]) }, cancellationToken: cancellationToken)).ConfigureAwait(false))
            .ToLookup(row => row.TrackId);
        return [.. rows.Select(row => row.ToDto([.. artists[row.Id]
            .Select(artist => new TrackArtistDto(artist.Id, artist.Name, Core.Database.EnumText.Parse<ArtistRole>(artist.Role)))
            .OrderBy(artist => artist.Role)]))];
    }

    private sealed class ArtistRow
    {
        public Guid Id { get; init; }

        public Guid LibraryId { get; init; }

        public string Name { get; init; } = string.Empty;

        public string SortName { get; init; } = string.Empty;

        public Guid? MusicBrainzArtistId { get; init; }

        public long AlbumCount { get; init; }

        public long Total { get; init; }

        public ArtistDto ToDto() => new(Id, LibraryId, Name, SortName, (int)AlbumCount) { MusicBrainzArtistId = MusicBrainzArtistId };
    }

    private sealed class AlbumRow
    {
        public Guid Id { get; init; }

        public Guid LibraryId { get; init; }

        public string Title { get; init; } = string.Empty;

        public int? Year { get; init; }

        public DateTimeOffset DateAdded { get; init; }

        public ExternalIds ExternalIds { get; init; } = ExternalIds.Empty;

        public string AlbumArtist { get; init; } = string.Empty;

        public bool IsCompilation { get; init; }

        public string? PrimaryType { get; init; }

        public string? ReleaseDate { get; init; }

        public int? OriginalYear { get; init; }

        public long TrackCount { get; init; }

        public long? DurationMs { get; init; }

        public long Total { get; init; }

        public AlbumDto ToDto(IReadOnlyList<ArtistRefDto> artists, IReadOnlyList<string> genres) =>
            new(Id, LibraryId, Title, AlbumArtist, artists, IsCompilation, (int)TrackCount, DateAdded)
            {
                Year = Year,
                ReleaseDate = ReleaseDate,
                OriginalYear = OriginalYear,
                PrimaryType = PrimaryType,
                DurationMs = DurationMs,
                Genres = genres,
                ExternalIds = new ExternalIdsDto(ExternalIds.Values),
            };
    }

    private sealed class TrackRow
    {
        public Guid Id { get; init; }

        public Guid AlbumId { get; init; }

        public string AlbumTitle { get; init; } = string.Empty;

        public string Title { get; init; } = string.Empty;

        public int? TrackNumber { get; init; }

        public long? DurationMs { get; init; }

        public int DiscNumber { get; init; }

        public string? ArtistCredit { get; init; }

        public string? Work { get; init; }

        public string? MovementName { get; init; }

        public int? MovementNumber { get; init; }

        public int? MovementCount { get; init; }

        public bool HasLyrics { get; init; }

        public TrackDto ToDto(IReadOnlyList<TrackArtistDto> artists) =>
            new(Id, AlbumId, AlbumTitle, Title, DiscNumber, artists, HasLyrics)
            {
                TrackNumber = TrackNumber,
                DurationMs = DurationMs,
                ArtistCredit = ArtistCredit,
                Work = Work,
                MovementName = MovementName,
                MovementNumber = MovementNumber,
                MovementCount = MovementCount,
            };
    }

    private sealed class AlbumArtistRow
    {
        public Guid AlbumId { get; init; }

        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;
    }

    private sealed class TrackArtistRow
    {
        public Guid TrackId { get; init; }

        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public string Role { get; init; } = string.Empty;
    }

    private sealed class GenreOfRow
    {
        public Guid ItemId { get; init; }

        public string Name { get; init; } = string.Empty;
    }

    private sealed class GenreRow
    {
        public string Name { get; init; } = string.Empty;

        public long AlbumCount { get; init; }
    }

    private sealed class PlaylistRow
    {
        public Guid Id { get; init; }

        public string Name { get; init; } = string.Empty;

        public DateTimeOffset DateCreated { get; init; }

        public DateTimeOffset DateModified { get; init; }

        public long TrackCount { get; init; }

        public long DurationMs { get; init; }
    }

    private sealed class DiscRow
    {
        public int Number { get; init; }

        public string Subtitle { get; init; } = string.Empty;
    }
}
