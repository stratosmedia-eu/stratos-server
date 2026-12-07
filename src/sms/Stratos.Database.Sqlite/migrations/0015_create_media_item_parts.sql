-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-06.3, the same change as the PostgreSQL provider's 0015: the further files of an item (the parts of a split film,
-- the versions of a film). The first file of an item stays in media_items and media_item_files.

CREATE TABLE media_item_parts (
    id            TEXT    NOT NULL PRIMARY KEY,
    media_item_id TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    root_id       TEXT    NOT NULL REFERENCES library_roots (id) DEFERRABLE INITIALLY DEFERRED,
    path          TEXT    NOT NULL,
    part_number   INTEGER NULL,
    version_name  TEXT    NULL,
    size_bytes    INTEGER NOT NULL,
    modified_at   TEXT    NOT NULL,
    missing_since TEXT    NULL,
    CONSTRAINT media_item_parts_path_not_empty CHECK (path <> ''),
    CONSTRAINT media_item_parts_part_number_positive CHECK (part_number >= 1),
    CONSTRAINT media_item_parts_version_name_not_empty CHECK (version_name <> ''),
    CONSTRAINT media_item_parts_size_not_negative CHECK (size_bytes >= 0)
) STRICT;

CREATE UNIQUE INDEX media_item_parts_root_path_key ON media_item_parts (root_id, path);
CREATE INDEX media_item_parts_item_idx ON media_item_parts (media_item_id);
CREATE INDEX media_item_parts_missing_since_idx ON media_item_parts (missing_since) WHERE missing_since IS NOT NULL;
