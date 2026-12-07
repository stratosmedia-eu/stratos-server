-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-02, the same change as the PostgreSQL provider's 0021: an image may be 'embedded' (a picture inside a media file;
-- root_id and location name that file). SQLite cannot change a CHECK constraint, so the table is rebuilt with the same
-- columns and constraint names and its rows are copied. Nothing references this table.

CREATE TABLE media_item_images_rebuilt (
    media_item_id TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    -- An image type key ('primary', 'backdrop', 'logo', 'thumb'); the application checks it, plugins may add types.
    type          TEXT    NOT NULL,
    ordinal       INTEGER NOT NULL,
    -- 'local' (a file below root_id), 'remote' (an https URL), or 'embedded' (a picture inside the file below root_id).
    source        TEXT    NOT NULL,
    root_id       TEXT    NULL REFERENCES library_roots (id) DEFERRABLE INITIALLY DEFERRED,
    location      TEXT    NOT NULL,
    tag           TEXT    NOT NULL,
    blur_hash     TEXT    NOT NULL,
    width         INTEGER NOT NULL,
    height        INTEGER NOT NULL,
    modified_at   TEXT    NOT NULL,
    CONSTRAINT media_item_images_pkey PRIMARY KEY (media_item_id, type, ordinal),
    CONSTRAINT media_item_images_type_not_empty CHECK (type <> ''),
    CONSTRAINT media_item_images_ordinal_not_negative CHECK (ordinal >= 0),
    CONSTRAINT media_item_images_source_known CHECK (source IN ('local', 'remote', 'embedded')),
    CONSTRAINT media_item_images_root_for_local CHECK ((source IN ('local', 'embedded')) = (root_id IS NOT NULL)),
    CONSTRAINT media_item_images_location_not_empty CHECK (location <> ''),
    CONSTRAINT media_item_images_tag_not_empty CHECK (tag <> ''),
    CONSTRAINT media_item_images_blur_hash_not_empty CHECK (blur_hash <> ''),
    CONSTRAINT media_item_images_size_positive CHECK (width > 0 AND height > 0)
) STRICT;

INSERT INTO media_item_images_rebuilt (media_item_id, type, ordinal, source, root_id, location, tag, blur_hash, width, height, modified_at)
SELECT media_item_id, type, ordinal, source, root_id, location, tag, blur_hash, width, height, modified_at FROM media_item_images;

DROP TABLE media_item_images;

ALTER TABLE media_item_images_rebuilt RENAME TO media_item_images;
