-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- The library page lists the top-level items of a library in title order (MediaItemQueries.ListByLibraryAsync).
-- Here the index of 0002 was already in the right collation (the column is declared stratos_unicode), but it
-- held every episode and track, which the page never shows.
--
-- This one holds top-level items only, as in the PostgreSQL provider, so a page is read from the index in
-- order. The collation is written out so the index does not depend on the column's declaration.

DROP INDEX media_items_library_sort_title_idx;

CREATE INDEX media_items_library_sort_title_idx
    ON media_items (library_id, sort_title COLLATE stratos_unicode, id)
    WHERE parent_id IS NULL;
