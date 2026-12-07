-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- Media streams (GLOSSARY: media stream): the video, audio, and subtitle tracks the probe found in an
-- item's file. A stream has no ID of its own; a new probe replaces all streams of the item.

CREATE TABLE media_streams (
    media_item_id TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    -- The index of the stream inside the file, as FFmpeg numbers it ("index" is a reserved word).
    stream_index  INTEGER NOT NULL,
    kind          TEXT    NOT NULL,
    codec         TEXT    NOT NULL,
    profile       TEXT    NULL,
    level         INTEGER NULL,
    -- Bits per second.
    bitrate       INTEGER NULL,
    language      TEXT    NULL,
    title         TEXT    NULL,
    is_default    INTEGER NOT NULL,
    is_forced     INTEGER NOT NULL,
    -- Video only.
    width         INTEGER NULL,
    height        INTEGER NULL,
    frame_rate    REAL    NULL,
    bit_depth     INTEGER NULL,
    hdr           TEXT    NULL,
    -- Audio only.
    channels      INTEGER NULL,
    sample_rate   INTEGER NULL,
    CONSTRAINT media_streams_pkey PRIMARY KEY (media_item_id, stream_index),
    CONSTRAINT media_streams_index_not_negative CHECK (stream_index >= 0),
    CONSTRAINT media_streams_kind_known CHECK (kind IN ('video', 'audio', 'subtitle')),
    CONSTRAINT media_streams_codec_not_empty CHECK (codec <> ''),
    CONSTRAINT media_streams_is_default_is_boolean CHECK (is_default IN (0, 1)),
    CONSTRAINT media_streams_is_forced_is_boolean CHECK (is_forced IN (0, 1)),
    CONSTRAINT media_streams_hdr_known CHECK (hdr IN ('sdr', 'hdr10', 'hdr10Plus', 'hlg', 'dolbyVision')),
    CONSTRAINT media_streams_video_fields_on_video
        CHECK (kind = 'video' OR (width IS NULL AND height IS NULL AND frame_rate IS NULL AND bit_depth IS NULL AND hdr IS NULL)),
    CONSTRAINT media_streams_audio_fields_on_audio
        CHECK (kind = 'audio' OR (channels IS NULL AND sample_rate IS NULL)),
    CONSTRAINT media_streams_forced_on_subtitle CHECK (kind = 'subtitle' OR NOT is_forced)
) STRICT;
