-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-06: the number of an item among its siblings (the episode in a season, the season in a series; season 0 is the
-- specials) and the last number of a file that holds a range (S01E01-E02). NULL when the item has no number.
-- A range cannot end before it starts; a range without a start is refused by the entity, not by a check.

ALTER TABLE media_items
    ADD COLUMN index_number     integer NULL,
    ADD COLUMN index_number_end integer NULL,
    ADD CONSTRAINT media_items_index_number_not_negative CHECK (index_number >= 0),
    ADD CONSTRAINT media_items_index_number_range CHECK (index_number_end IS NULL OR index_number_end >= index_number);
