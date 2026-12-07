-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PHOTO-01: photos, the seventh media type (after v1; the plugin is off unless a server turns it on).
--  * A picture or a video taken with a camera is an item (media_items, kind 'photo'); the folder it is in is a container
--    item ('photoAlbum'). This table holds what only photos have, read from EXIF.
--  * taken_at is UTC. taken_at_source says how sure it is: 'exif' (with its UTC offset), 'exifLocal' (the camera's
--    local time, stored as if UTC), or 'file' (the file's modification time).
--  * latitude/longitude tell where a household lives: stored for a later map, never returned by the API yet.

CREATE TABLE plugin_photos_photos (
    media_item_id   uuid             PRIMARY KEY,
    library_id      uuid             NOT NULL,
    is_video        boolean          NOT NULL,
    taken_at        timestamptz      NULL,
    taken_at_source text             NULL,
    camera_make     text             NULL,
    camera_model    text             NULL,
    orientation     integer          NULL,
    width           integer          NULL,
    height          integer          NULL,
    latitude        double precision NULL,
    longitude       double precision NULL,
    CONSTRAINT plugin_photos_photos_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_photos_photos_taken_at_source_known CHECK (taken_at_source IN ('exif', 'exifLocal', 'file')),
    CONSTRAINT plugin_photos_photos_taken_at_with_source CHECK ((taken_at IS NULL) = (taken_at_source IS NULL)),
    CONSTRAINT plugin_photos_photos_orientation_known CHECK (orientation BETWEEN 1 AND 8),
    CONSTRAINT plugin_photos_photos_size_positive CHECK (width > 0 AND height > 0),
    CONSTRAINT plugin_photos_photos_latitude_range CHECK (latitude BETWEEN -90 AND 90),
    CONSTRAINT plugin_photos_photos_longitude_range CHECK (longitude BETWEEN -180 AND 180)
);

-- The timeline: newest first per library.
CREATE INDEX plugin_photos_photos_timeline_idx ON plugin_photos_photos (library_id, taken_at DESC, media_item_id);
