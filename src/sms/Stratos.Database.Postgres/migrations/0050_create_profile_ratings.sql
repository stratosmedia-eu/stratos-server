-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-08.5a: a profile's own star rating of an item, one row per profile and item. stars is stored as halves: 1 to 10
-- is 0.5 to 5.0 stars in half steps. rated_at is when the rating was made.

CREATE TABLE profile_ratings (
    profile_id    uuid        NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    media_item_id uuid        NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    stars         smallint    NOT NULL,
    rated_at      timestamptz NOT NULL,
    CONSTRAINT profile_ratings_pkey PRIMARY KEY (profile_id, media_item_id),
    CONSTRAINT profile_ratings_stars_in_halves CHECK (stars BETWEEN 1 AND 10)
);

-- The cascade when an item is deleted.
CREATE INDEX profile_ratings_media_item_id_idx ON profile_ratings (media_item_id);
