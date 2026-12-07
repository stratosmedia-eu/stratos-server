-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- LIB-03: what the library scan knows about the file of an item. One row per item that is a file (an item with
-- root_id and path); parents such as a series have none. Written by the scanner only, never by item edits.
--  * size_bytes, modified_at: the file as last seen. modified_at has microseconds, like every timestamp here, and the
--    scanner cuts the file system's time to that, so an unchanged file always compares equal.
--  * missing_since: set when a scan of a reachable root did not find the file (LIB-03.3); the item is deleted after a
--    grace period. NULL while the file is there.
--  * next_stage: the next stage of the scan pipeline this item still needs ('probing', 'fetchingMetadata',
--    'fetchingImages', ScanPhase in camelCase); NULL when it has been through every stage. stage_attempts,
--    stage_error and stage_retry_at describe the failures of that stage (LIB-03.2).

CREATE TABLE media_item_files (
    media_item_id  uuid        PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    size_bytes     bigint      NOT NULL,
    modified_at    timestamptz NOT NULL,
    missing_since  timestamptz NULL,
    next_stage     text        NULL,
    stage_attempts integer     NOT NULL,
    stage_error    text        NULL,
    stage_retry_at timestamptz NULL,
    CONSTRAINT media_item_files_size_not_negative CHECK (size_bytes >= 0),
    CONSTRAINT media_item_files_next_stage_known
        CHECK (next_stage IN ('probing', 'fetchingMetadata', 'fetchingImages')),
    CONSTRAINT media_item_files_stage_attempts_not_negative CHECK (stage_attempts >= 0)
);

-- The grace-period sweep and the stage worker look only at the few rows that wait for something.
CREATE INDEX media_item_files_missing_since_idx ON media_item_files (missing_since) WHERE missing_since IS NOT NULL;
CREATE INDEX media_item_files_next_stage_idx ON media_item_files (stage_retry_at) WHERE next_stage IS NOT NULL;
