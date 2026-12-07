-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-08.3a: ratings of an item from outside services, one row per source. The scale is fixed by the source (10 for
-- tmdb and imdb, 100 for the others) and stored with the value so a client never has to guess it.

CREATE TABLE media_item_ratings_external (
    media_item_id uuid             NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    source        text             NOT NULL,
    value         double precision NOT NULL,
    scale         double precision NOT NULL,
    vote_count    integer          NULL,
    CONSTRAINT media_item_ratings_external_pkey PRIMARY KEY (media_item_id, source),
    CONSTRAINT media_item_ratings_external_source_known CHECK (source IN ('tmdb', 'imdb', 'rotten_tomatoes_critics', 'rotten_tomatoes_audience', 'metacritic')),
    CONSTRAINT media_item_ratings_external_scale_known CHECK (scale IN (10, 100)),
    CONSTRAINT media_item_ratings_external_value_in_scale CHECK (value >= 0 AND value <= scale),
    CONSTRAINT media_item_ratings_external_vote_count_not_negative CHECK (vote_count IS NULL OR vote_count >= 0)
);
