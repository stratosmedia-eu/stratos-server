-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-07: the cast and crew of an item, from the metadata provider (TMDb credits). A fetch replaces all rows of an item.
-- ordinal is the place among all of the item's people (actors in billing order, then directors, then writers).
-- image_url is the https address of the picture at the source; the server downloads it once and serves it itself.

CREATE TABLE media_item_people (
    media_item_id uuid   NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    ordinal       integer NOT NULL,
    kind          text   NOT NULL,
    name          text   NOT NULL,
    role          text   NULL,
    source_id     bigint NULL,
    image_url     text   NULL,
    CONSTRAINT media_item_people_pkey PRIMARY KEY (media_item_id, ordinal),
    CONSTRAINT media_item_people_ordinal_not_negative CHECK (ordinal >= 0),
    CONSTRAINT media_item_people_kind_known CHECK (kind IN ('actor', 'director', 'writer')),
    CONSTRAINT media_item_people_name_not_empty CHECK (name <> '')
);
