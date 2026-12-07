-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- The library page lists the top-level items of a library in title order (MediaItemQueries.ListByLibraryAsync).
-- The index of 0002 could not serve it: it was built in the database's default collation, while the query
-- orders by "und-x-icu", the order both providers share (DB-05.2); PostgreSQL only walks an index for an
-- ORDER BY in the index's own collation. It also held every episode and track, which the page never shows.
--
-- This one holds top-level items only, in the collation of the query, so a page is read from the index in
-- order and the page's count is answered from the same index.

DROP INDEX media_items_library_sort_title_idx;

CREATE INDEX media_items_library_sort_title_idx
    ON media_items (library_id, sort_title COLLATE "und-x-icu", id)
    WHERE parent_id IS NULL;
