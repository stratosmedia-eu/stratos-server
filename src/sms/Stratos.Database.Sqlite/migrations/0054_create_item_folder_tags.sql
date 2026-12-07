-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- ORG-02: the names of the grouping folders an item lies below ("Korean", "4K", "Animated"). One row per item and tag.
-- tag_key is the name in NFC and lower case (names that differ only in case or Unicode form are one tag); tag is the
-- name as shown. source is where the tag came from: only 'folder' for now. The scan writes the rows again on every
-- scan; a series or season holds the union of the tags of what lies below it. The keys come from the application.

CREATE TABLE item_folder_tags (
    item_id  TEXT NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    tag_key  TEXT NOT NULL,
    tag      TEXT NOT NULL,
    source   TEXT NOT NULL DEFAULT 'folder' CHECK (source IN ('folder')),
    CONSTRAINT item_folder_tags_pkey PRIMARY KEY (item_id, tag_key)
) STRICT;

-- The filter "?tag=": the items that carry a tag.
CREATE INDEX item_folder_tags_tag_key_idx ON item_folder_tags (tag_key, item_id);
