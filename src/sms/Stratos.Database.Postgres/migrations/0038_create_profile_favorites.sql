-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- GAPS #92: favourites (DECISIONS.md, per-profile features: keyed by profile_id). One row = the profile has marked the
-- item as a favourite; no row = it has not. created_at is when the mark was made (the newest favourites can come first).

CREATE TABLE profile_favorites (
    profile_id    uuid        NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    media_item_id uuid        NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    created_at    timestamptz NOT NULL,
    CONSTRAINT profile_favorites_pkey PRIMARY KEY (profile_id, media_item_id)
);

-- The cascade when an item is deleted.
CREATE INDEX profile_favorites_media_item_id_idx ON profile_favorites (media_item_id);
