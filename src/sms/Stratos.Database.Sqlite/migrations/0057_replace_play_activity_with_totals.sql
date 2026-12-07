-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- SECREVIEW-2026-11-05 M1 (D-25): the per-profile x item x day watch log is replaced by three totals that answer the
-- admin Dashboard and nothing more. No row links a profile to a title. Pre-alpha: the old rows are dropped, not converted.

DROP TABLE play_activity;

-- Server-wide plays and watch time per UTC day.
CREATE TABLE play_activity_days (
    day      TEXT    NOT NULL PRIMARY KEY,
    plays    INTEGER NOT NULL,
    watch_ms INTEGER NOT NULL,
    CONSTRAINT play_activity_days_not_negative CHECK (plays >= 0 AND watch_ms >= 0)
) STRICT;

-- Plays and watch time of an item per day, with no profile.
CREATE TABLE play_activity_items (
    media_item_id TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    day           TEXT    NOT NULL,
    plays         INTEGER NOT NULL,
    watch_ms      INTEGER NOT NULL,
    CONSTRAINT play_activity_items_pkey PRIMARY KEY (media_item_id, day),
    CONSTRAINT play_activity_items_not_negative CHECK (plays >= 0 AND watch_ms >= 0)
) STRICT;
CREATE INDEX play_activity_items_day_idx ON play_activity_items (day);

-- Plays and watch time of a profile per day, with no item.
CREATE TABLE play_activity_profiles (
    profile_id TEXT    NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    day        TEXT    NOT NULL,
    plays      INTEGER NOT NULL,
    watch_ms   INTEGER NOT NULL,
    CONSTRAINT play_activity_profiles_pkey PRIMARY KEY (profile_id, day),
    CONSTRAINT play_activity_profiles_not_negative CHECK (plays >= 0 AND watch_ms >= 0)
) STRICT;
CREATE INDEX play_activity_profiles_day_idx ON play_activity_profiles (day);
