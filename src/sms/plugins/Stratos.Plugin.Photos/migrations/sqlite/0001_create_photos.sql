-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PHOTO-01: SQLite's version of migrations/postgres/0001_create_photos.sql (the reference; its comments explain the
-- model). Types as in the provider's README: uuid and timestamptz are TEXT, boolean is INTEGER, double is REAL.

CREATE TABLE plugin_photos_photos (
    media_item_id   TEXT    NOT NULL PRIMARY KEY,
    library_id      TEXT    NOT NULL,
    is_video        INTEGER NOT NULL,
    taken_at        TEXT    NULL,
    taken_at_source TEXT    NULL,
    camera_make     TEXT    NULL,
    camera_model    TEXT    NULL,
    orientation     INTEGER NULL,
    width           INTEGER NULL,
    height          INTEGER NULL,
    latitude        REAL    NULL,
    longitude       REAL    NULL,
    CONSTRAINT plugin_photos_photos_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_photos_photos_is_video_is_boolean CHECK (is_video IN (0, 1)),
    CONSTRAINT plugin_photos_photos_taken_at_source_known CHECK (taken_at_source IN ('exif', 'exifLocal', 'file')),
    CONSTRAINT plugin_photos_photos_taken_at_with_source CHECK ((taken_at IS NULL) = (taken_at_source IS NULL)),
    CONSTRAINT plugin_photos_photos_orientation_known CHECK (orientation BETWEEN 1 AND 8),
    CONSTRAINT plugin_photos_photos_size_positive CHECK (width > 0 AND height > 0),
    CONSTRAINT plugin_photos_photos_latitude_range CHECK (latitude BETWEEN -90 AND 90),
    CONSTRAINT plugin_photos_photos_longitude_range CHECK (longitude BETWEEN -180 AND 180)
) STRICT;

CREATE INDEX plugin_photos_photos_timeline_idx ON plugin_photos_photos (library_id, taken_at DESC, media_item_id);
