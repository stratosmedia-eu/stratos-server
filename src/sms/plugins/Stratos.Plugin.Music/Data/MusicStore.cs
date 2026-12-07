// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Data.Common;
using Dapper;
using Stratos.Core.Database;
using Stratos.Plugin.Music.Lyrics;
using Stratos.Plugin.Music.Model;
using Stratos.Sdk.Music;

namespace Stratos.Plugin.Music.Data;

/// <summary>The music store on either database: the Dapper calls are shared, the statements come from <see cref="MusicSql"/>.</summary>
/// <param name="db">Opens connections to the server's database.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
internal sealed class MusicStore(IDbConnectionFactory db, MusicSql sql) : IMusicStore
{
    /// <inheritdoc/>
    public async Task<MusicArtist> EnsureArtistAsync(MusicArtist candidate, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.InsertArtistIfNew, candidate, cancellationToken: cancellationToken)).ConfigureAwait(false);

        // The insert did nothing when the key was taken, perhaps by another scan just now: read what is stored.
        var row = await connection.QuerySingleAsync<ArtistRow>(new CommandDefinition(
            sql.SelectArtistByKey, new { candidate.LibraryId, candidate.IdentityKey }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row.ToArtist();
    }

    /// <inheritdoc/>
    public async Task<MusicArtist?> GetArtistAsync(Guid artistId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<ArtistRow>(new CommandDefinition(
            sql.SelectArtist, new { Id = artistId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row?.ToArtist();
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<MusicArtist>> ListArtistsAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<ArtistRow>(new CommandDefinition(
            sql.SelectArtists, new { LibraryId = libraryId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => row.ToArtist())];
    }

    /// <inheritdoc/>
    public async Task<Guid?> FindAlbumAsync(Guid libraryId, string groupingKey, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(groupingKey);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.QuerySingleOrDefaultAsync<Guid?>(new CommandDefinition(
            sql.SelectAlbumIdByKey, new { LibraryId = libraryId, GroupingKey = groupingKey }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<AlbumDetails?> GetAlbumAsync(Guid albumId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var key = new { Id = albumId };
        var row = await connection.QuerySingleOrDefaultAsync<AlbumRow>(new CommandDefinition(sql.SelectAlbum, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var artists = await connection.QueryAsync<Guid>(new CommandDefinition(sql.SelectAlbumArtists, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var discs = await connection.QueryAsync<DiscRow>(new CommandDefinition(sql.SelectDiscs, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var genres = await connection.QueryAsync<string>(new CommandDefinition(sql.SelectGenres, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return new AlbumDetails(row.AlbumId, row.LibraryId, row.GroupingKey, row.AlbumArtist)
        {
            ArtistIds = [.. artists],
            PrimaryType = row.PrimaryType,
            IsCompilation = row.IsCompilation,
            ReleaseDate = row.ReleaseDate,
            OriginalYear = row.OriginalYear,
            MusicBrainzReleaseId = row.MusicBrainzReleaseId,
            MusicBrainzReleaseGroupId = row.MusicBrainzReleaseGroupId,
            Discs = [.. discs.Select(disc => new MusicDisc(disc.Number, disc.Subtitle))],
            Genres = [.. genres],
        };
    }

    /// <inheritdoc/>
    public async Task SaveAlbumAsync(AlbumDetails album, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(album);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.UpsertAlbum, new
        {
            album.AlbumId,
            album.LibraryId,
            album.GroupingKey,
            album.AlbumArtist,
            album.PrimaryType,
            album.IsCompilation,
            album.ReleaseDate,
            album.OriginalYear,
            album.MusicBrainzReleaseId,
            album.MusicBrainzReleaseGroupId,
        }, cancellationToken).ConfigureAwait(false);

        var key = new { Id = album.AlbumId };
        await ExecuteAsync(connection, transaction, sql.DeleteAlbumArtists, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertAlbumArtist,
            album.ArtistIds.Distinct().Select((artistId, position) => new { OwnerId = album.AlbumId, ArtistId = artistId, Position = position }).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.DeleteDiscs, key, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertDisc,
            album.Discs.DistinctBy(disc => disc.Number).Select(disc => new { OwnerId = album.AlbumId, disc.Number, disc.Subtitle }).ToArray(),
            cancellationToken).ConfigureAwait(false);
        await ReplaceGenresAsync(connection, transaction, album.AlbumId, album.Genres, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<TrackDetails?> GetTrackAsync(Guid trackId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var key = new { Id = trackId };
        var row = await connection.QuerySingleOrDefaultAsync<TrackRow>(new CommandDefinition(sql.SelectTrack, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var artists = await connection.QueryAsync<TrackArtistRow>(new CommandDefinition(sql.SelectTrackArtists, key, cancellationToken: cancellationToken)).ConfigureAwait(false);
        var genres = await connection.QueryAsync<string>(new CommandDefinition(sql.SelectGenres, key, cancellationToken: cancellationToken)).ConfigureAwait(false);

        // The roles come back in text order; the list keeps the order of the enum, so it reads the same as it was saved.
        return new TrackDetails(row.TrackId, row.DiscNumber)
        {
            ArtistCredit = row.ArtistCredit,
            Artists = [.. artists.Select(artist => new TrackArtist(artist.ArtistId, EnumText.Parse<ArtistRole>(artist.Role))).OrderBy(artist => artist.Role)],
            Work = row.Work,
            MovementName = row.MovementName,
            MovementNumber = row.MovementNumber,
            MovementCount = row.MovementCount,
            Isrc = row.Isrc,
            MusicBrainzRecordingId = row.MusicBrainzRecordingId,
            MusicBrainzTrackId = row.MusicBrainzTrackId,
            Genres = [.. genres],
        };
    }

    /// <inheritdoc/>
    public async Task SaveTrackAsync(TrackDetails track, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(track);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await using var transaction = await connection.BeginTransactionAsync(cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.UpsertTrack, new
        {
            track.TrackId,
            track.DiscNumber,
            track.ArtistCredit,
            track.Work,
            track.MovementName,
            track.MovementNumber,
            track.MovementCount,
            track.Isrc,
            track.MusicBrainzRecordingId,
            track.MusicBrainzTrackId,
        }, cancellationToken).ConfigureAwait(false);

        await ExecuteAsync(connection, transaction, sql.DeleteTrackArtists, new { Id = track.TrackId }, cancellationToken).ConfigureAwait(false);
        var artists = track.Artists
            .Distinct()
            .GroupBy(artist => artist.Role)
            .SelectMany(role => role.Select((artist, position) => new { OwnerId = track.TrackId, artist.ArtistId, Role = EnumText.ToText(artist.Role), Position = position }))
            .ToArray();
        await ExecuteAsync(connection, transaction, sql.InsertTrackArtist, artists, cancellationToken).ConfigureAwait(false);
        await ReplaceGenresAsync(connection, transaction, track.TrackId, track.Genres, cancellationToken).ConfigureAwait(false);
        await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<int> DeleteUnusedArtistsAsync(Guid libraryId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        return await connection.ExecuteAsync(new CommandDefinition(sql.DeleteUnusedArtists, new { LibraryId = libraryId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<TrackLyrics?> GetLyricsAsync(Guid trackId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<LyricsRow>(new CommandDefinition(sql.SelectLyrics, new { Id = trackId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        if (row is null)
        {
            return null;
        }

        var lines = row.Synced is null ? [] : LrcParser.Parse(row.Synced).Lines;
        return new TrackLyrics(row.TrackId, EnumText.Parse<LyricsSource>(row.Source), lines, row.Plain, row.IsInstrumental, row.CheckedAt);
    }

    /// <inheritdoc/>
    public async Task SaveLyricsAsync(TrackLyrics lyrics, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(lyrics);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertLyrics, new
        {
            lyrics.TrackId,
            Source = EnumText.ToText(lyrics.Source),
            Synced = lyrics.IsSynced ? LrcParser.Format(lyrics.Lines) : null,
            lyrics.Plain,
            lyrics.IsInstrumental,
            lyrics.CheckedAt,
        }, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private async Task ReplaceGenresAsync(DbConnection connection, DbTransaction transaction, Guid itemId, IReadOnlyList<string> genres, CancellationToken cancellationToken)
    {
        await ExecuteAsync(connection, transaction, sql.DeleteGenres, new { Id = itemId }, cancellationToken).ConfigureAwait(false);
        await ExecuteAsync(connection, transaction, sql.InsertGenre,
            CleanGenres(genres).Select((name, position) => new { OwnerId = itemId, Position = position, Name = name }).ToArray(),
            cancellationToken).ConfigureAwait(false);
    }

    // Genres compare without case, so "Rock" and "rock" in one tag are one genre; the first spelling stays.
    private static IEnumerable<string> CleanGenres(IReadOnlyList<string> genres) =>
        genres.Select(MusicText.Clean).OfType<string>().DistinctBy(genre => genre.ToLowerInvariant());

    private static async Task ExecuteAsync(DbConnection connection, DbTransaction transaction, string statement, object parameters, CancellationToken cancellationToken)
    {
        // A list with no rows inserts nothing; Dapper would still run the statement once per element, so none.
        if (parameters is Array { Length: 0 })
        {
            return;
        }

        await connection.ExecuteAsync(new CommandDefinition(statement, parameters, transaction, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    private sealed class ArtistRow
    {
        public Guid Id { get; init; }

        public Guid LibraryId { get; init; }

        public string Name { get; init; } = string.Empty;

        public string SortName { get; init; } = string.Empty;

        public string IdentityKey { get; init; } = string.Empty;

        public Guid? MusicBrainzArtistId { get; init; }

        public DateTimeOffset DateAdded { get; init; }

        public MusicArtist ToArtist() => new(Id, LibraryId, Name, SortName, IdentityKey, MusicBrainzArtistId, DateAdded);
    }

    private sealed class AlbumRow
    {
        public Guid AlbumId { get; init; }

        public Guid LibraryId { get; init; }

        public string GroupingKey { get; init; } = string.Empty;

        public string AlbumArtist { get; init; } = string.Empty;

        public string? PrimaryType { get; init; }

        public bool IsCompilation { get; init; }

        public string? ReleaseDate { get; init; }

        public int? OriginalYear { get; init; }

        public Guid? MusicBrainzReleaseId { get; init; }

        public Guid? MusicBrainzReleaseGroupId { get; init; }
    }

    private sealed class DiscRow
    {
        public int Number { get; init; }

        public string Subtitle { get; init; } = string.Empty;
    }

    private sealed class TrackRow
    {
        public Guid TrackId { get; init; }

        public int DiscNumber { get; init; }

        public string? ArtistCredit { get; init; }

        public string? Work { get; init; }

        public string? MovementName { get; init; }

        public int? MovementNumber { get; init; }

        public int? MovementCount { get; init; }

        public string? Isrc { get; init; }

        public Guid? MusicBrainzRecordingId { get; init; }

        public Guid? MusicBrainzTrackId { get; init; }
    }

    private sealed class LyricsRow
    {
        public Guid TrackId { get; init; }

        public string Source { get; init; } = string.Empty;

        public string? Synced { get; init; }

        public string? Plain { get; init; }

        public bool IsInstrumental { get; init; }

        public DateTimeOffset CheckedAt { get; init; }
    }

    private sealed class TrackArtistRow
    {
        public Guid ArtistId { get; init; }

        public string Role { get; init; } = string.Empty;
    }
}
