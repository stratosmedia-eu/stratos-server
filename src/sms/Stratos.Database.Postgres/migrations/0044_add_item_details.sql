-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-08.1 and VID-08.4: the simple, uncontroversial details.
-- Items get release and air dates, series status, original language, edition, popularity and vote count, and the
-- child lists production countries, studios and networks, and TMDb keywords (kept apart from the owner's labels).
-- Streams get the colour, chroma, codec tag, reference frame and channel layout details that ffprobe gives, and
-- a BCP-47 language tag. The same number and name as the SQLite provider's 0044; the SQLite file states the same rules
-- in its own terms.

ALTER TABLE media_items
    ADD COLUMN release_date      date             NULL,
    ADD COLUMN first_air_date    date             NULL,
    ADD COLUMN last_air_date     date             NULL,
    -- Series only: 'continuing' or 'ended' (TMDb's other statuses are not stored).
    ADD COLUMN series_status     text             NULL,
    -- ISO 639-1 or 639-2 code, lower case.
    ADD COLUMN original_language text             NULL,
    -- The label of a version, such as "Director's Cut". Owner-edited; never a provider value.
    ADD COLUMN edition           text             NULL,
    ADD COLUMN popularity        double precision NULL,
    ADD COLUMN vote_count        integer          NULL,
    ADD CONSTRAINT media_items_series_status_known CHECK (series_status IN ('continuing', 'ended')),
    ADD CONSTRAINT media_items_original_language_format CHECK (original_language ~ '^[a-z]{2,3}$'),
    ADD CONSTRAINT media_items_edition_not_empty CHECK (edition <> ''),
    ADD CONSTRAINT media_items_popularity_not_negative CHECK (popularity >= 0),
    ADD CONSTRAINT media_items_vote_count_not_negative CHECK (vote_count >= 0),
    ADD CONSTRAINT media_items_air_dates_in_order CHECK (last_air_date >= first_air_date);

-- The countries the production was made in, ISO 3166-1 alpha-2, in no particular order (a set).
CREATE TABLE media_item_production_countries (
    media_item_id uuid NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    country       text NOT NULL,
    CONSTRAINT media_item_production_countries_pkey PRIMARY KEY (media_item_id, country),
    CONSTRAINT media_item_production_countries_country_is_code CHECK (country ~ '^[A-Z]{2}$')
);

-- Studios (films) and networks (series), in the order the provider lists them. A fetch replaces all rows of an item.
CREATE TABLE media_item_companies (
    media_item_id uuid    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    kind          text    NOT NULL,
    position      integer NOT NULL,
    name          text    NOT NULL,
    CONSTRAINT media_item_companies_pkey PRIMARY KEY (media_item_id, kind, position),
    CONSTRAINT media_item_companies_kind_known CHECK (kind IN ('studio', 'network')),
    CONSTRAINT media_item_companies_position_not_negative CHECK (position >= 0),
    CONSTRAINT media_item_companies_name_not_empty CHECK (name <> '')
);

-- TMDb keywords. Not the owner's labels: the provider owns these rows and a refresh replaces them.
CREATE TABLE media_item_keywords (
    media_item_id uuid NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    keyword       text NOT NULL,
    CONSTRAINT media_item_keywords_pkey PRIMARY KEY (media_item_id, keyword),
    CONSTRAINT media_item_keywords_keyword_not_empty CHECK (keyword <> '')
);

-- Stream details (VID-08.4). Video-only fields are NULL on audio and subtitle streams, audio-only on the others.
ALTER TABLE media_streams
    ADD COLUMN color_primaries    text    NULL,
    ADD COLUMN color_transfer     text    NULL,
    ADD COLUMN color_matrix       text    NULL,
    ADD COLUMN color_range        text    NULL,
    ADD COLUMN chroma_subsampling text    NULL,
    ADD COLUMN codec_tag          text    NULL,
    ADD COLUMN reference_frames   integer NULL,
    ADD COLUMN channel_layout     text    NULL,
    ADD COLUMN language_tag       text    NULL,
    ADD CONSTRAINT media_streams_color_primaries_on_video CHECK (color_primaries IS NULL OR kind = 'video'),
    ADD CONSTRAINT media_streams_color_transfer_on_video CHECK (color_transfer IS NULL OR kind = 'video'),
    ADD CONSTRAINT media_streams_color_matrix_on_video CHECK (color_matrix IS NULL OR kind = 'video'),
    ADD CONSTRAINT media_streams_color_range_on_video CHECK (color_range IS NULL OR kind = 'video'),
    ADD CONSTRAINT media_streams_chroma_subsampling_on_video CHECK (chroma_subsampling IS NULL OR kind = 'video'),
    ADD CONSTRAINT media_streams_codec_tag_on_video CHECK (codec_tag IS NULL OR kind = 'video'),
    ADD CONSTRAINT media_streams_reference_frames_on_video CHECK (reference_frames IS NULL OR kind = 'video'),
    ADD CONSTRAINT media_streams_channel_layout_on_audio CHECK (channel_layout IS NULL OR kind = 'audio'),
    ADD CONSTRAINT media_streams_color_range_known CHECK (color_range IN ('limited', 'full')),
    ADD CONSTRAINT media_streams_reference_frames_not_negative CHECK (reference_frames >= 0),
    ADD CONSTRAINT media_streams_codec_tag_not_empty CHECK (codec_tag <> ''),
    ADD CONSTRAINT media_streams_language_tag_not_empty CHECK (language_tag <> '');
