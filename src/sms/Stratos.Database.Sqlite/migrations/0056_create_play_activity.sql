-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- SSM-10.2, the same changes as the PostgreSQL provider's 0056: what was played per day, for the admin Dashboard
-- (history, top played, top users). One row per profile, item and UTC day: a play count and the milliseconds watched.
-- Numbers only; the rows are removed with the profile or the item and after 90 days.

CREATE TABLE play_activity (
    profile_id    TEXT    NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    media_item_id TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    day           TEXT    NOT NULL,
    plays         INTEGER NOT NULL,
    watch_ms      INTEGER NOT NULL,
    CONSTRAINT play_activity_pkey PRIMARY KEY (profile_id, media_item_id, day),
    CONSTRAINT play_activity_not_negative CHECK (plays >= 0 AND watch_ms >= 0)
) STRICT;

-- The history and the top lists read by day; the cascade of an item reads by item.
CREATE INDEX play_activity_day_idx ON play_activity (day);
CREATE INDEX play_activity_media_item_id_idx ON play_activity (media_item_id);
