-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- Items (GLOSSARY: item, external ID, content rating). One table for every media type: what is specific
-- to a media type lives in its plugin's own tables.

CREATE TABLE media_items (
    id            uuid        PRIMARY KEY,
    library_id    uuid        NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    parent_id     uuid        NULL,
    -- An item kind key ('movie', 'episode'). Plugins define kinds, so there is no list to check against.
    kind          text        NOT NULL,
    title         text        NOT NULL,
    sort_title    text        NOT NULL,
    year          integer     NULL,
    -- Where the file is: a root of the item's library and the path below it, '/' between segments.
    -- Both are set or both are NULL (a series or an album has no file). Never an absolute path.
    root_id       uuid        NULL,
    path          text        NULL,
    duration_ms   bigint      NULL,
    -- {"tmdb": "603", "imdb": "tt0133093"}; {} when the item has none.
    external_ids  jsonb       NOT NULL,
    date_added    timestamptz NOT NULL,
    date_modified timestamptz NOT NULL,
    CONSTRAINT media_items_kind_not_empty CHECK (kind <> ''),
    CONSTRAINT media_items_title_not_empty CHECK (title <> ''),
    CONSTRAINT media_items_sort_title_not_empty CHECK (sort_title <> ''),
    CONSTRAINT media_items_year_in_range CHECK (year BETWEEN 1 AND 9999),
    CONSTRAINT media_items_not_own_parent CHECK (parent_id <> id),
    CONSTRAINT media_items_root_with_path CHECK ((root_id IS NULL) = (path IS NULL)),
    CONSTRAINT media_items_path_not_empty CHECK (path <> ''),
    CONSTRAINT media_items_duration_not_negative CHECK (duration_ms >= 0),
    CONSTRAINT media_items_external_ids_is_object CHECK (jsonb_typeof(external_ids) = 'object'),
    CONSTRAINT media_items_modified_not_before_added CHECK (date_modified >= date_added),
    -- Target of the two foreign keys below.
    CONSTRAINT media_items_id_library_key UNIQUE (id, library_id),
    -- A parent is in the same library as its children. Library access is a hard boundary (D-13),
    -- so an item must never hang under a parent from another library.
    CONSTRAINT media_items_parent_fkey FOREIGN KEY (parent_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    -- The root belongs to the item's library. Removing a root that still has items is an error: the
    -- command deletes those items first, on purpose. The check waits for the end of the transaction, so
    -- deleting a whole library (which removes its roots and its items in one statement) passes.
    CONSTRAINT media_items_root_fkey FOREIGN KEY (root_id, library_id)
        REFERENCES library_roots (id, library_id) DEFERRABLE INITIALLY DEFERRED
);

-- One file is one item (MediaItemErrors.PathTaken). Also finds an item by its path during a scan.
CREATE UNIQUE INDEX media_items_root_path_key ON media_items (root_id, path);

-- Browsing a library in title order with keyset paging (sort_title, then id as the tie-breaker).
CREATE INDEX media_items_library_sort_title_idx ON media_items (library_id, sort_title, id);

-- Children of an item (seasons of a series, episodes of a season), and the cascade when a parent is deleted.
CREATE INDEX media_items_parent_id_idx ON media_items (parent_id);

-- Certifications of an item: one row per country, with the raw value and the minimum age it was
-- normalized to (D-13). min_age is NULL when the certification is not known to the normalizer.
CREATE TABLE media_item_ratings (
    media_item_id uuid    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    country       text    NOT NULL,
    certification text    NOT NULL,
    min_age       integer NULL,
    CONSTRAINT media_item_ratings_pkey PRIMARY KEY (media_item_id, country),
    CONSTRAINT media_item_ratings_country_is_code CHECK (country ~ '^[A-Z]{2}$'),
    CONSTRAINT media_item_ratings_certification_not_empty CHECK (certification <> ''),
    CONSTRAINT media_item_ratings_min_age_not_negative CHECK (min_age >= 0)
);
