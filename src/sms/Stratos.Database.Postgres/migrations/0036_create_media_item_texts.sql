-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-07 (GAPS #91): the texts of an item that the metadata providers (local .nfo first, then TMDb) deliver, so the
-- detail page can show them. One row per item in media_item_texts: overview, tagline, original title (when it differs),
-- community rating (0 to 10), the provider the texts came from (source) and when they were fetched (fetched_at; the
-- 6-month refresh of VID-02.5 reads it). media_item_genres: the genres in display order. A fetch replaces all of an
-- item's rows. Certifications stay in media_item_ratings.

CREATE TABLE media_item_texts (
    media_item_id    uuid             NOT NULL PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    overview         text             NULL,
    tagline          text             NULL,
    original_title   text             NULL,
    community_rating double precision NULL,
    source           text             NOT NULL,
    fetched_at       timestamptz      NOT NULL,
    CONSTRAINT media_item_texts_source_not_empty CHECK (source <> ''),
    CONSTRAINT media_item_texts_rating_range CHECK (community_rating IS NULL OR community_rating BETWEEN 0 AND 10)
);

CREATE TABLE media_item_genres (
    media_item_id uuid    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    position      integer NOT NULL,
    name          text    NOT NULL,
    CONSTRAINT media_item_genres_pkey PRIMARY KEY (media_item_id, position),
    CONSTRAINT media_item_genres_position_not_negative CHECK (position >= 0),
    CONSTRAINT media_item_genres_name_not_empty CHECK (name <> '')
);
