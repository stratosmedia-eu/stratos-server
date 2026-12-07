-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- ENG-04: how the server's own measurement of an item's video bitrate ended, one row per item, for one version of its file
-- (size_bytes and modified_at as the scan saw it). bitrate: bits per second, written into media_streams too; NULL when the
-- file could not be measured, so it is not tried again until the file changes. The row is the mark that a rate was measured.

CREATE TABLE media_bitrate_measurements (
    media_item_id uuid        PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    stream_index  integer     NOT NULL,
    size_bytes    bigint      NOT NULL,
    modified_at   timestamptz NOT NULL,
    bitrate       bigint      NULL,
    CONSTRAINT media_bitrate_measurements_index_not_negative CHECK (stream_index >= 0),
    CONSTRAINT media_bitrate_measurements_size_not_negative CHECK (size_bytes >= 0),
    CONSTRAINT media_bitrate_measurements_bitrate_positive CHECK (bitrate > 0)
);
