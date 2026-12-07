-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PHOTO-01, the same change as the PostgreSQL provider's 0023: the media type 'photo'.
--
-- SQLite cannot change a CHECK constraint, and the usual rebuild (new table, copy, drop, rename) is not safe for
-- libraries: it is the parent of many tables with ON DELETE CASCADE, foreign keys cannot be switched off inside the
-- migration's transaction, and dropping or renaming the parent then deletes or re-points the children's rows. Widening
-- an IN list changes nothing stored on disk, so this uses SQLite's documented procedure for such changes
-- (lang_altertable.html, "Making Other Kinds Of Table Schema Changes"): edit the table's CREATE statement in
-- sqlite_schema, reload the schema, and bump the schema cookie (a throw-away table) so open connections reload too.
-- Sqlite0022MigrationTests checks it with data in place.

PRAGMA writable_schema = ON;

UPDATE sqlite_schema
SET sql = replace(sql,
    'CHECK (media_type IN (''video'', ''music'', ''audiobook'', ''podcast'', ''ebook'', ''comic''))',
    'CHECK (media_type IN (''video'', ''music'', ''audiobook'', ''podcast'', ''ebook'', ''comic'', ''photo''))')
WHERE type = 'table' AND name = 'libraries';

PRAGMA writable_schema = RESET;

CREATE TABLE stratos_schema_cookie_0022 (unused INTEGER) STRICT;
DROP TABLE stratos_schema_cookie_0022;
