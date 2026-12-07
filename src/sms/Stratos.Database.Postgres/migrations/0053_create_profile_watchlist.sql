-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PROG-06: the items a profile has put on its own list ("My list"). One row per profile and item; added_at is when the
-- item was added (the newest come first). The keys come from the application.

CREATE TABLE profile_watchlist (
    profile_id uuid        NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    item_id    uuid        NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    added_at   timestamptz NOT NULL,
    CONSTRAINT profile_watchlist_pkey PRIMARY KEY (profile_id, item_id)
);

-- The cascade when an item is deleted.
CREATE INDEX profile_watchlist_item_id_idx ON profile_watchlist (item_id);
