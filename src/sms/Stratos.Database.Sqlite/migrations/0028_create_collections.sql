-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- COLL-01 (GLOSSARY: collection): named groups of titles from any library and media type.
--  * collections: owned by the server (profile_id IS NULL, managed by server admins) or by one profile (private to it,
--    D-14). item_order is how the members are played and listed: 'release' (year, then title) or 'manual' (position).
--    An automatic collection (COLL-02) names where it comes from: source ('tmdbCollection', 'comicStoryArc', ...; plugins
--    define them, so there is no list) and source_key (the identifier there). Only server collections are automatic, and
--    one source key makes one collection.
--  * collection_items: the members, each once, with its position (0-based; gaps are allowed, the order is what counts)
--    and whether automation put it there. A title deleted from its library leaves every collection (cascade).
--  * collection_exclusions: titles a person removed by hand from an automatic collection; automation never adds them back.
--  * collection_images: the collection's own artwork (COLL-02 from TMDb, COLL-05 uploaded). Without one, clients show
--    the members' posters.
--  * libraries.collections_*: the per-library switches of COLL-02 (create automatically, from N titles) and COLL-03
--    (show collections instead of their titles). Automatic collections start on for video libraries that hold films.
-- Members of a library the profile may not see stay stored; every read filters them out (D-13).

CREATE TABLE collections (
    id            TEXT        NOT NULL PRIMARY KEY,
    profile_id    TEXT        NULL REFERENCES profiles (id) ON DELETE CASCADE,
    name          TEXT        NOT NULL,
    sort_name     TEXT        NOT NULL COLLATE stratos_unicode,
    overview      TEXT        NULL,
    item_order    TEXT        NOT NULL,
    source        TEXT        NULL,
    source_key    TEXT        NULL,
    date_created  TEXT        NOT NULL,
    date_modified TEXT        NOT NULL,
    CONSTRAINT collections_name_length CHECK (length(name) BETWEEN 1 AND 200),
    CONSTRAINT collections_sort_name_length CHECK (length(sort_name) BETWEEN 1 AND 200),
    CONSTRAINT collections_overview_length CHECK (length(overview) BETWEEN 1 AND 10000),
    CONSTRAINT collections_item_order_known CHECK (item_order IN ('release', 'manual')),
    CONSTRAINT collections_source_with_key CHECK ((source IS NULL) = (source_key IS NULL)),
    CONSTRAINT collections_source_not_empty CHECK (source <> '' AND source_key <> ''),
    CONSTRAINT collections_source_only_for_server CHECK (source IS NULL OR profile_id IS NULL),
    CONSTRAINT collections_modified_not_before_created CHECK (date_modified >= date_created)
) STRICT;

CREATE INDEX collections_profile_idx ON collections (profile_id, sort_name);

CREATE UNIQUE INDEX collections_source_key ON collections (source, source_key) WHERE source IS NOT NULL;

CREATE TABLE collection_items (
    collection_id TEXT        NOT NULL REFERENCES collections (id) ON DELETE CASCADE,
    item_id       TEXT        NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    position      INTEGER     NOT NULL,
    is_automatic  INTEGER     NOT NULL,
    date_added    TEXT        NOT NULL,
    CONSTRAINT collection_items_pkey PRIMARY KEY (collection_id, item_id),
    CONSTRAINT collection_items_position_not_negative CHECK (position >= 0),
    CONSTRAINT collection_items_is_automatic_is_boolean CHECK (is_automatic IN (0, 1))
) STRICT;

CREATE INDEX collection_items_item_idx ON collection_items (item_id);

CREATE TABLE collection_exclusions (
    collection_id TEXT        NOT NULL REFERENCES collections (id) ON DELETE CASCADE,
    item_id       TEXT        NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    date_excluded TEXT        NOT NULL,
    CONSTRAINT collection_exclusions_pkey PRIMARY KEY (collection_id, item_id)
) STRICT;

CREATE INDEX collection_exclusions_item_idx ON collection_exclusions (item_id);

CREATE TABLE collection_images (
    collection_id TEXT        NOT NULL REFERENCES collections (id) ON DELETE CASCADE,
    type          TEXT        NOT NULL,
    ordinal       INTEGER     NOT NULL,
    source        TEXT        NOT NULL,
    location      TEXT        NOT NULL,
    tag           TEXT        NOT NULL,
    blur_hash     TEXT        NOT NULL,
    width         INTEGER     NOT NULL,
    height        INTEGER     NOT NULL,
    modified_at   TEXT        NOT NULL,
    CONSTRAINT collection_images_pkey PRIMARY KEY (collection_id, type, ordinal),
    CONSTRAINT collection_images_type_not_empty CHECK (type <> ''),
    CONSTRAINT collection_images_ordinal_not_negative CHECK (ordinal >= 0),
    CONSTRAINT collection_images_source_known CHECK (source IN ('remote', 'uploaded')),
    CONSTRAINT collection_images_location_not_empty CHECK (location <> ''),
    CONSTRAINT collection_images_tag_not_empty CHECK (tag <> ''),
    CONSTRAINT collection_images_blur_hash_not_empty CHECK (blur_hash <> ''),
    CONSTRAINT collection_images_size_positive CHECK (width > 0 AND height > 0)
) STRICT;

ALTER TABLE libraries ADD COLUMN collections_automatic INTEGER NOT NULL DEFAULT 0
    CONSTRAINT libraries_collections_automatic_is_boolean CHECK (collections_automatic IN (0, 1));
ALTER TABLE libraries ADD COLUMN collections_min_titles INTEGER NOT NULL DEFAULT 2
    CONSTRAINT libraries_collections_min_titles_positive CHECK (collections_min_titles >= 1);
ALTER TABLE libraries ADD COLUMN collections_collapse INTEGER NOT NULL DEFAULT 0
    CONSTRAINT libraries_collections_collapse_is_boolean CHECK (collections_collapse IN (0, 1));

UPDATE libraries SET collections_automatic = 1 WHERE media_type = 'video' AND content IN ('films', 'mixed');
