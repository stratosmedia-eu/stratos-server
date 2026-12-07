-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- Media streams (GLOSSARY: media stream): the video, audio, and subtitle tracks the probe found in an
-- item's file. A stream has no ID of its own; a new probe replaces all streams of the item.

CREATE TABLE media_streams (
    media_item_id uuid             NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    -- The index of the stream inside the file, as FFmpeg numbers it ("index" is a reserved word).
    stream_index  integer          NOT NULL,
    kind          text             NOT NULL,
    codec         text             NOT NULL,
    profile       text             NULL,
    level         integer          NULL,
    -- Bits per second.
    bitrate       bigint           NULL,
    language      text             NULL,
    title         text             NULL,
    is_default    boolean          NOT NULL,
    is_forced     boolean          NOT NULL,
    -- Video only.
    width         integer          NULL,
    height        integer          NULL,
    frame_rate    double precision NULL,
    bit_depth     integer          NULL,
    hdr           text             NULL,
    -- Audio only.
    channels      integer          NULL,
    sample_rate   integer          NULL,
    CONSTRAINT media_streams_pkey PRIMARY KEY (media_item_id, stream_index),
    CONSTRAINT media_streams_index_not_negative CHECK (stream_index >= 0),
    CONSTRAINT media_streams_kind_known CHECK (kind IN ('video', 'audio', 'subtitle')),
    CONSTRAINT media_streams_codec_not_empty CHECK (codec <> ''),
    CONSTRAINT media_streams_hdr_known CHECK (hdr IN ('sdr', 'hdr10', 'hdr10Plus', 'hlg', 'dolbyVision')),
    CONSTRAINT media_streams_video_fields_on_video
        CHECK (kind = 'video' OR (width IS NULL AND height IS NULL AND frame_rate IS NULL AND bit_depth IS NULL AND hdr IS NULL)),
    CONSTRAINT media_streams_audio_fields_on_audio
        CHECK (kind = 'audio' OR (channels IS NULL AND sample_rate IS NULL)),
    CONSTRAINT media_streams_forced_on_subtitle CHECK (kind = 'subtitle' OR NOT is_forced)
);
