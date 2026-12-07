-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- CMX-02: page positions belong to the Comics plugin; playback_states.position_ms remains a duration.

CREATE TABLE plugin_comics_reading_states (
    profile_id TEXT    NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    issue_id   TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    page       INTEGER NOT NULL,
    page_count INTEGER NOT NULL,
    updated_at TEXT    NOT NULL,
    CONSTRAINT plugin_comics_reading_states_pkey PRIMARY KEY (profile_id, issue_id),
    CONSTRAINT plugin_comics_reading_states_page_bounds CHECK (page >= 1 AND page_count >= 1 AND page <= page_count)
) STRICT;

CREATE INDEX plugin_comics_reading_states_continue_idx
    ON plugin_comics_reading_states (profile_id, updated_at DESC, issue_id) WHERE page < page_count;
