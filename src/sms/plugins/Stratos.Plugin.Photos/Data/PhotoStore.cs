// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using Dapper;
using Stratos.Core.Database;
using Stratos.Plugin.Photos.Model;

namespace Stratos.Plugin.Photos.Data;

/// <summary>The photo store on either database: the Dapper calls are shared, the statements come from <see cref="PhotoSql"/>.</summary>
/// <param name="db">Opens connections to the server's database.</param>
/// <param name="sql">The statements in the active provider's dialect.</param>
internal sealed class PhotoStore(IDbConnectionFactory db, PhotoSql sql) : IPhotoStore
{
    /// <inheritdoc/>
    public async Task SavePhotoAsync(PhotoDetails photo, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(photo);
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        await connection.ExecuteAsync(new CommandDefinition(sql.UpsertPhoto, photo, cancellationToken: cancellationToken)).ConfigureAwait(false);
    }

    /// <inheritdoc/>
    public async Task<PhotoDetails?> GetPhotoAsync(Guid photoId, CancellationToken cancellationToken = default)
    {
        await using var connection = await db.CreateConnectionAsync(cancellationToken).ConfigureAwait(false);
        var row = await connection.QuerySingleOrDefaultAsync<PhotoRow>(new CommandDefinition(sql.SelectPhoto, new { Id = photoId }, cancellationToken: cancellationToken)).ConfigureAwait(false);
        return row is null ? null : new PhotoDetails(row.PhotoId, row.LibraryId, row.IsVideo)
        {
            TakenAt = row.TakenAt,
            TakenAtSource = row.TakenAtSource,
            CameraMake = row.CameraMake,
            CameraModel = row.CameraModel,
            Orientation = row.Orientation,
            Width = row.Width,
            Height = row.Height,
            Latitude = row.Latitude,
            Longitude = row.Longitude,
        };
    }

    private sealed class PhotoRow
    {
        public Guid PhotoId { get; init; }

        public Guid LibraryId { get; init; }

        public bool IsVideo { get; init; }

        public DateTimeOffset? TakenAt { get; init; }

        public string? TakenAtSource { get; init; }

        public string? CameraMake { get; init; }

        public string? CameraModel { get; init; }

        public int? Orientation { get; init; }

        public int? Width { get; init; }

        public int? Height { get; init; }

        public double? Latitude { get; init; }

        public double? Longitude { get; init; }
    }
}
