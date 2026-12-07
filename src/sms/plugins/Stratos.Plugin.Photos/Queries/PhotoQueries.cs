// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Plugin.Photos.Data;
using Stratos.Sdk.Photos;

namespace Stratos.Plugin.Photos.Queries;

/// <summary>The photos API's reads with Dapper, shaped for the screen (code-style: queries skip the domain).</summary>
/// <param name="db">Opens connections to the server's database.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
internal sealed class PhotoQueries(IDbConnectionFactory db, PhotoSql sql) : IPhotoQueries
{
    /// <inheritdoc/>
    public async Task<(IReadOnlyList<PhotoDto> Items, int Total)> ListTimelineAsync(IReadOnlyCollection<Guid> libraryIds, int offset, int limit, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);
        if (libraryIds.Count == 0)
        {
            return ([], 0);
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = (await connection.QueryAsync<TimelineRow>(new CommandDefinition(
            sql.SelectTimeline, new { LibraryIds = sql.IdList(libraryIds), Offset = offset, Limit = limit }, cancellationToken: cancellationToken)).ConfigureAwait(false)).ToArray();
        return ([.. rows.Select(row => new PhotoDto(row.Id, row.LibraryId, row.Title, row.IsVideo, row.AlbumId, row.TakenAt)
        {
            Width = row.Width,
            Height = row.Height,
            CameraMake = row.CameraMake,
            CameraModel = row.CameraModel,
            HasLocation = row.HasLocation,
        })], rows.Length == 0 ? 0 : (int)rows[0].Total);
    }

    /// <inheritdoc/>
    public async Task<IReadOnlyList<PhotoAlbumDto>> ListAlbumsAsync(IReadOnlyCollection<Guid> libraryIds, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(libraryIds);
        if (libraryIds.Count == 0)
        {
            return [];
        }

        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var rows = await connection.QueryAsync<AlbumRow>(new CommandDefinition(
            sql.SelectAlbums, new { LibraryIds = sql.IdList(libraryIds) }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return [.. rows.Select(row => new PhotoAlbumDto(row.Id, row.LibraryId, row.Title, (int)row.PhotoCount, row.FirstTakenAt, row.LastTakenAt))];
    }

    private sealed class TimelineRow
    {
        public Guid Id { get; init; }

        public Guid LibraryId { get; init; }

        public Guid? AlbumId { get; init; }

        public string Title { get; init; } = string.Empty;

        public bool IsVideo { get; init; }

        public DateTimeOffset? TakenAt { get; init; }

        public int? Width { get; init; }

        public int? Height { get; init; }

        public string? CameraMake { get; init; }

        public string? CameraModel { get; init; }

        public bool HasLocation { get; init; }

        public long Total { get; init; }
    }

    private sealed class AlbumRow
    {
        public Guid Id { get; init; }

        public Guid LibraryId { get; init; }

        public string Title { get; init; } = string.Empty;

        public long PhotoCount { get; init; }

        public DateTimeOffset? FirstTakenAt { get; init; }

        public DateTimeOffset? LastTakenAt { get; init; }
    }
}
