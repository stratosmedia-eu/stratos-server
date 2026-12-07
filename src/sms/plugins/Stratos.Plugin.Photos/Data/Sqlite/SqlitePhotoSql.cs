// SPDX-License-Identifier: AGPL-3.0-only
// Copyright (c) Stratos Contributors. See LICENSE in the project root.

using System.Globalization;
using System.Text.Json;

namespace Stratos.Plugin.Photos.Data.Sqlite;

/// <summary>The statements of the photo store and queries in SQLite (D-15); written like the PostgreSQL ones. A list of IDs is a JSON array read with <c>json_each</c>.</summary>
internal static class SqlitePhotoSql
{
    /// <summary>The provider name, as in <c>Database:Provider</c>.</summary>
    public const string ProviderName = "sqlite";

    /// <summary>Gets the statements.</summary>
    public static PhotoSql Instance { get; } = new()
    {
        Provider = ProviderName,
        IdList = ids => JsonSerializer.Serialize(ids.Select(id => id.ToString("D", CultureInfo.InvariantCulture))),
        UpsertPhoto = """
            INSERT INTO plugin_photos_photos (media_item_id, library_id, is_video, taken_at, taken_at_source, camera_make, camera_model,
                                              orientation, width, height, latitude, longitude)
            VALUES (@PhotoId, @LibraryId, @IsVideo, @TakenAt, @TakenAtSource, @CameraMake, @CameraModel,
                    @Orientation, @Width, @Height, @Latitude, @Longitude)
            ON CONFLICT (media_item_id) DO UPDATE SET
                library_id = excluded.library_id, is_video = excluded.is_video, taken_at = excluded.taken_at,
                taken_at_source = excluded.taken_at_source, camera_make = excluded.camera_make, camera_model = excluded.camera_model,
                orientation = excluded.orientation, width = excluded.width, height = excluded.height,
                latitude = excluded.latitude, longitude = excluded.longitude
            """,
        SelectPhoto = """
            SELECT media_item_id AS photo_id, library_id, is_video, taken_at, taken_at_source, camera_make, camera_model,
                   orientation, width, height, latitude, longitude
            FROM plugin_photos_photos WHERE media_item_id = @Id
            """,
        SelectTimeline = """
            SELECT i.id, i.library_id, i.parent_id AS album_id, i.title, p.is_video, p.taken_at, p.width, p.height,
                   p.camera_make, p.camera_model, (p.latitude IS NOT NULL) AS has_location, count(*) OVER () AS total
            FROM plugin_photos_photos p
            JOIN media_items i ON i.id = p.media_item_id
            WHERE p.library_id IN (SELECT value FROM json_each(@LibraryIds))
            ORDER BY p.taken_at IS NULL, p.taken_at DESC, i.id DESC
            LIMIT @Limit OFFSET @Offset
            """,
        SelectAlbums = """
            SELECT a.id, a.library_id, a.title, count(p.media_item_id) AS photo_count,
                   min(p.taken_at) AS first_taken_at, max(p.taken_at) AS last_taken_at
            FROM media_items a
            JOIN media_items i ON i.parent_id = a.id
            JOIN plugin_photos_photos p ON p.media_item_id = i.id
            WHERE a.library_id IN (SELECT value FROM json_each(@LibraryIds)) AND a.kind = 'photoAlbum'
            GROUP BY a.id, a.library_id, a.title
            ORDER BY max(p.taken_at) IS NULL, max(p.taken_at) DESC, a.id
            """,
    };
}
