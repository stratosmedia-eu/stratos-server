-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-04.2, the same change as the PostgreSQL provider's 0017: the images of an item, with the BlurHash and the size
-- of the original. The pixels stay where they are (a library root, or the cache directory for a download).

CREATE TABLE media_item_images (
    media_item_id TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    -- An image type key ('primary', 'backdrop', 'logo', 'thumb'); the application checks it, plugins may add types.
    type          TEXT    NOT NULL,
    ordinal       INTEGER NOT NULL,
    -- 'local' (a file below root_id) or 'remote' (an https URL).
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
    CONSTRAINT media_item_images_source_known CHECK (source IN ('local', 'remote')),
    CONSTRAINT media_item_images_root_for_local CHECK ((source = 'local') = (root_id IS NOT NULL)),
    CONSTRAINT media_item_images_location_not_empty CHECK (location <> ''),
    CONSTRAINT media_item_images_tag_not_empty CHECK (tag <> ''),
    CONSTRAINT media_item_images_blur_hash_not_empty CHECK (blur_hash <> ''),
    CONSTRAINT media_item_images_size_positive CHECK (width > 0 AND height > 0)
) STRICT;
