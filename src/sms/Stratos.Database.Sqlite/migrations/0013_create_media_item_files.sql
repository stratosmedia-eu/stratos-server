-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- LIB-03, the same change as the PostgreSQL provider's 0013: what the library scan knows about the file of an item
-- (size, modification time with microseconds, missing since, next pipeline stage and its failures).

CREATE TABLE media_item_files (
    media_item_id  TEXT    NOT NULL PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    size_bytes     INTEGER NOT NULL,
    modified_at    TEXT    NOT NULL,
    missing_since  TEXT    NULL,
    next_stage     TEXT    NULL,
    stage_attempts INTEGER NOT NULL,
    stage_error    TEXT    NULL,
    stage_retry_at TEXT    NULL,
    CONSTRAINT media_item_files_size_not_negative CHECK (size_bytes >= 0),
    CONSTRAINT media_item_files_next_stage_known
        CHECK (next_stage IN ('probing', 'fetchingMetadata', 'fetchingImages')),
    CONSTRAINT media_item_files_stage_attempts_not_negative CHECK (stage_attempts >= 0)
) STRICT;

CREATE INDEX media_item_files_missing_since_idx ON media_item_files (missing_since) WHERE missing_since IS NOT NULL;
CREATE INDEX media_item_files_next_stage_idx ON media_item_files (stage_retry_at) WHERE next_stage IS NOT NULL;
