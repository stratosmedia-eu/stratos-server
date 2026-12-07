-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- Progress (GLOSSARY: progress): a profile's position and played state for one item.

CREATE TABLE playback_states (
    profile_id     uuid        NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    media_item_id  uuid        NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    position_ms    bigint      NOT NULL,
    is_played      boolean     NOT NULL,
    -- NULL for an item that was marked played or unplayed without ever being played.
    last_played_at timestamptz NULL,
    CONSTRAINT playback_states_pkey PRIMARY KEY (profile_id, media_item_id),
    CONSTRAINT playback_states_position_not_negative CHECK (position_ms >= 0)
);

-- The cascade when an item is deleted, and "who has progress on this item".
CREATE INDEX playback_states_media_item_id_idx ON playback_states (media_item_id);
