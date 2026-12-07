-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- SUB-01: the subtitle files that lie next to an item's video (Movie.hr.srt, Movie.en.forced.ass). The scan replaces
-- all rows of an item at once. The path is relative to the item's root. The stream index a client sees is not stored: it
-- follows from the order of the paths and the item's embedded streams (SubtitleTrackIndex).

CREATE TABLE subtitle_files (
    media_item_id       TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    path                TEXT    NOT NULL,
    codec               TEXT    NOT NULL,
    language            TEXT    NULL,
    title               TEXT    NULL,
    is_forced           INTEGER NOT NULL,
    is_hearing_impaired INTEGER NOT NULL,
    is_default          INTEGER NOT NULL,
    size_bytes          INTEGER NOT NULL,
    modified_at         TEXT    NOT NULL,
    CONSTRAINT subtitle_files_pkey PRIMARY KEY (media_item_id, path),
    CONSTRAINT subtitle_files_path_not_empty CHECK (path <> ''),
    CONSTRAINT subtitle_files_codec_not_empty CHECK (codec <> ''),
    CONSTRAINT subtitle_files_flags_are_boolean CHECK (is_forced IN (0, 1) AND is_hearing_impaired IN (0, 1) AND is_default IN (0, 1)),
    CONSTRAINT subtitle_files_size_not_negative CHECK (size_bytes >= 0)
) STRICT;
