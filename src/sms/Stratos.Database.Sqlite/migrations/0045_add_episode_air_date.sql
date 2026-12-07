-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-08 episode air date.
-- Dates use the same checked YYYY-MM-DD representation as 0044.

ALTER TABLE media_items ADD COLUMN episode_air_date TEXT NULL
    CONSTRAINT media_items_episode_air_date_format CHECK (episode_air_date IS NULL OR (episode_air_date GLOB '[0-9][0-9][0-9][0-9]-[0-1][0-9]-[0-3][0-9]' AND date(episode_air_date) IS episode_air_date));
