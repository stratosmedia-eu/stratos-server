-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-08.1 and VID-08.4: the simple, uncontroversial details. The
-- same number and name as the PostgreSQL provider's 0044; the same rules, in SQLite's terms:
-- - dates are TEXT 'YYYY-MM-DD', checked by GLOB for the shape and by date() for the calendar: date() of a valid date is the
--   same text; an overflowing day ('2026-02-31') comes back normalized ('2026-03-03'), an impossible month or day
--   ('2026-19-39') comes back NULL, and IS makes either case a failed check, as PostgreSQL's date type refuses them;
-- - SQLite adds a column with its checks in one statement, so each check sits on the column it guards, named as in PostgreSQL;
-- - the rules a column check cannot state alone (the air dates in order) sit on the column added last.

ALTER TABLE media_items ADD COLUMN release_date TEXT NULL
    CONSTRAINT media_items_release_date_format CHECK (release_date IS NULL OR (release_date GLOB '[0-9][0-9][0-9][0-9]-[0-1][0-9]-[0-3][0-9]' AND date(release_date) IS release_date));
ALTER TABLE media_items ADD COLUMN first_air_date TEXT NULL
    CONSTRAINT media_items_first_air_date_format CHECK (first_air_date IS NULL OR (first_air_date GLOB '[0-9][0-9][0-9][0-9]-[0-1][0-9]-[0-3][0-9]' AND date(first_air_date) IS first_air_date));
ALTER TABLE media_items ADD COLUMN last_air_date TEXT NULL
    CONSTRAINT media_items_last_air_date_format CHECK (last_air_date IS NULL OR (last_air_date GLOB '[0-9][0-9][0-9][0-9]-[0-1][0-9]-[0-3][0-9]' AND date(last_air_date) IS last_air_date))
    CONSTRAINT media_items_air_dates_in_order CHECK (last_air_date IS NULL OR first_air_date IS NULL OR last_air_date >= first_air_date);
ALTER TABLE media_items ADD COLUMN series_status TEXT NULL
    CONSTRAINT media_items_series_status_known CHECK (series_status IS NULL OR series_status IN ('continuing', 'ended'));
ALTER TABLE media_items ADD COLUMN original_language TEXT NULL
    CONSTRAINT media_items_original_language_format CHECK (original_language IS NULL OR original_language GLOB '[a-z][a-z]' OR original_language GLOB '[a-z][a-z][a-z]');
ALTER TABLE media_items ADD COLUMN edition TEXT NULL
    CONSTRAINT media_items_edition_not_empty CHECK (edition IS NULL OR edition <> '');
ALTER TABLE media_items ADD COLUMN popularity REAL NULL
    CONSTRAINT media_items_popularity_not_negative CHECK (popularity IS NULL OR popularity >= 0);
ALTER TABLE media_items ADD COLUMN vote_count INTEGER NULL
    CONSTRAINT media_items_vote_count_not_negative CHECK (vote_count IS NULL OR vote_count >= 0);

-- The countries the production was made in, ISO 3166-1 alpha-2, in no particular order (a set).
CREATE TABLE media_item_production_countries (
    media_item_id TEXT NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    country       TEXT NOT NULL,
    CONSTRAINT media_item_production_countries_pkey PRIMARY KEY (media_item_id, country),
    CONSTRAINT media_item_production_countries_country_is_code CHECK (country GLOB '[A-Z][A-Z]')
) STRICT;

-- Studios (films) and networks (series), in the order the provider lists them. A fetch replaces all rows of an item.
CREATE TABLE media_item_companies (
    media_item_id TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    kind          TEXT    NOT NULL,
    position      INTEGER NOT NULL,
    name          TEXT    NOT NULL,
    CONSTRAINT media_item_companies_pkey PRIMARY KEY (media_item_id, kind, position),
    CONSTRAINT media_item_companies_kind_known CHECK (kind IN ('studio', 'network')),
    CONSTRAINT media_item_companies_position_not_negative CHECK (position >= 0),
    CONSTRAINT media_item_companies_name_not_empty CHECK (name <> '')
) STRICT;

-- TMDb keywords. Not the owner's labels: the provider owns these rows and a refresh replaces them.
CREATE TABLE media_item_keywords (
    media_item_id TEXT NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    keyword       TEXT NOT NULL,
    CONSTRAINT media_item_keywords_pkey PRIMARY KEY (media_item_id, keyword),
    CONSTRAINT media_item_keywords_keyword_not_empty CHECK (keyword <> '')
) STRICT;

-- Stream details (VID-08.4). Video-only fields are NULL on audio and subtitle streams, audio-only on the others.
ALTER TABLE media_streams ADD COLUMN color_primaries TEXT NULL
    CONSTRAINT media_streams_color_primaries_on_video CHECK (color_primaries IS NULL OR kind = 'video');
ALTER TABLE media_streams ADD COLUMN color_transfer TEXT NULL
    CONSTRAINT media_streams_color_transfer_on_video CHECK (color_transfer IS NULL OR kind = 'video');
ALTER TABLE media_streams ADD COLUMN color_matrix TEXT NULL
    CONSTRAINT media_streams_color_matrix_on_video CHECK (color_matrix IS NULL OR kind = 'video');
ALTER TABLE media_streams ADD COLUMN color_range TEXT NULL
    CONSTRAINT media_streams_color_range_on_video CHECK (color_range IS NULL OR kind = 'video')
    CONSTRAINT media_streams_color_range_known CHECK (color_range IS NULL OR color_range IN ('limited', 'full'));
ALTER TABLE media_streams ADD COLUMN chroma_subsampling TEXT NULL
    CONSTRAINT media_streams_chroma_subsampling_on_video CHECK (chroma_subsampling IS NULL OR kind = 'video');
ALTER TABLE media_streams ADD COLUMN codec_tag TEXT NULL
    CONSTRAINT media_streams_codec_tag_on_video CHECK (codec_tag IS NULL OR kind = 'video')
    CONSTRAINT media_streams_codec_tag_not_empty CHECK (codec_tag IS NULL OR codec_tag <> '');
ALTER TABLE media_streams ADD COLUMN reference_frames INTEGER NULL
    CONSTRAINT media_streams_reference_frames_on_video CHECK (reference_frames IS NULL OR kind = 'video')
    CONSTRAINT media_streams_reference_frames_not_negative CHECK (reference_frames IS NULL OR reference_frames >= 0);
ALTER TABLE media_streams ADD COLUMN channel_layout TEXT NULL
    CONSTRAINT media_streams_channel_layout_on_audio CHECK (channel_layout IS NULL OR kind = 'audio');
ALTER TABLE media_streams ADD COLUMN language_tag TEXT NULL
    CONSTRAINT media_streams_language_tag_not_empty CHECK (language_tag IS NULL OR language_tag <> '');
