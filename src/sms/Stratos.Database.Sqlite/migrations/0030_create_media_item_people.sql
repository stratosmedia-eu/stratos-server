-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-07: the cast and crew of an item, from the metadata provider (TMDb credits). A fetch replaces all rows of an item.
-- ordinal is the place among all of the item's people (actors in billing order, then directors, then writers).
-- image_url is the https address of the picture at the source; the server downloads it once and serves it itself.

CREATE TABLE media_item_people (
    media_item_id TEXT    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    ordinal       INTEGER NOT NULL,
    kind          TEXT    NOT NULL,
    name          TEXT    NOT NULL,
    role          TEXT    NULL,
    source_id     INTEGER NULL,
    image_url     TEXT    NULL,
    CONSTRAINT media_item_people_pkey PRIMARY KEY (media_item_id, ordinal),
    CONSTRAINT media_item_people_ordinal_not_negative CHECK (ordinal >= 0),
    CONSTRAINT media_item_people_kind_known CHECK (kind IN ('actor', 'director', 'writer')),
    CONSTRAINT media_item_people_name_not_empty CHECK (name <> '')
) STRICT;
