-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-06, the same change as the PostgreSQL provider's 0014: the number of an item among its siblings (the episode
-- in a season, the season in a series) and the last number of a file that holds a range (S01E01-E02).

ALTER TABLE media_items ADD COLUMN index_number INTEGER NULL
    CONSTRAINT media_items_index_number_not_negative CHECK (index_number >= 0);
ALTER TABLE media_items ADD COLUMN index_number_end INTEGER NULL
    CONSTRAINT media_items_index_number_range CHECK (index_number_end >= index_number);
