-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-04.2: the images of an item. The pixels stay where they are (a library root, or the cache directory for a
-- download); this table holds what a client needs before the image has loaded.
--  * type: an image type key ('primary', 'backdrop', 'logo', 'thumb'); ordinal: place among the images of that type.
--  * source: 'local' (a file below root_id, path in location) or 'remote' (an https URL in location).
--  * tag: changes whenever the original changes; it is part of the image URL and of the ETag.
--  * blur_hash, width, height: of the original.

CREATE TABLE media_item_images (
    media_item_id uuid        NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    type          text        NOT NULL,
    ordinal       integer     NOT NULL,
    source        text        NOT NULL,
    root_id       uuid        NULL REFERENCES library_roots (id) DEFERRABLE INITIALLY DEFERRED,
    location      text        NOT NULL,
    tag           text        NOT NULL,
    blur_hash     text        NOT NULL,
    width         integer     NOT NULL,
    height        integer     NOT NULL,
    modified_at   timestamptz NOT NULL,
    CONSTRAINT media_item_images_pkey PRIMARY KEY (media_item_id, type, ordinal),
    CONSTRAINT media_item_images_type_not_empty CHECK (type <> ''),
    CONSTRAINT media_item_images_ordinal_not_negative CHECK (ordinal >= 0),
    CONSTRAINT media_item_images_source_known CHECK (source IN ('local', 'remote')),
    CONSTRAINT media_item_images_root_for_local CHECK ((source = 'local') = (root_id IS NOT NULL)),
    CONSTRAINT media_item_images_location_not_empty CHECK (location <> ''),
    CONSTRAINT media_item_images_tag_not_empty CHECK (tag <> ''),
    CONSTRAINT media_item_images_blur_hash_not_empty CHECK (blur_hash <> ''),
    CONSTRAINT media_item_images_size_positive CHECK (width > 0 AND height > 0)
);
