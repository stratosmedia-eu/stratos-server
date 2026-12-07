-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- CAPI-40: finish counts per profile and item. Older played marks carry no playback history.

ALTER TABLE playback_states ADD COLUMN play_count integer NOT NULL DEFAULT 0
    CONSTRAINT playback_states_play_count_not_negative CHECK (play_count >= 0);
