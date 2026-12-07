-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-06.3: the further files of an item. A film split over several files (cd1/cd2, part1/part2) or kept in several
-- versions (Director's Cut, 4K) is one item; its first file is the item's own (media_items.root_id and path, with its
-- facts in media_item_files) and every file that joined it later is a row here.
--  * part_number: 1-based position in a split film; version_name: the edition or version. Either may be NULL, both
--    describe what the resolver read from the file name. Playback order and the choice of version are not stored here.
--  * size_bytes, modified_at, missing_since: the same as in media_item_files (LIB-03): the scan diffs, marks and
--    forgets each file on its own, after the same grace period. A row whose file is gone is deleted alone.
--  * The path is unique per root, like media_items.path.

CREATE TABLE media_item_parts (
    id            uuid        PRIMARY KEY,
    media_item_id uuid        NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    root_id       uuid        NOT NULL REFERENCES library_roots (id) DEFERRABLE INITIALLY DEFERRED,
    path          text        NOT NULL,
    part_number   integer     NULL,
    version_name  text        NULL,
    size_bytes    bigint      NOT NULL,
    modified_at   timestamptz NOT NULL,
    missing_since timestamptz NULL,
    CONSTRAINT media_item_parts_path_not_empty CHECK (path <> ''),
    CONSTRAINT media_item_parts_part_number_positive CHECK (part_number >= 1),
    CONSTRAINT media_item_parts_version_name_not_empty CHECK (version_name <> ''),
    CONSTRAINT media_item_parts_size_not_negative CHECK (size_bytes >= 0)
);

CREATE UNIQUE INDEX media_item_parts_root_path_key ON media_item_parts (root_id, path);
CREATE INDEX media_item_parts_item_idx ON media_item_parts (media_item_id);
CREATE INDEX media_item_parts_missing_since_idx ON media_item_parts (missing_since) WHERE missing_since IS NOT NULL;
