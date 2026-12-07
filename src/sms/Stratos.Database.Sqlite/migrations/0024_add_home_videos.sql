-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- HOMEVID-01, the same change as the PostgreSQL provider's 0024 (its comments explain the model).
--
-- Widening libraries_content_known: SQLite cannot change a CHECK constraint, and rebuilding libraries is not safe (it is
-- the parent of many tables with ON DELETE CASCADE, and foreign keys cannot be switched off inside the migration's
-- transaction). Widening an IN list changes nothing stored on disk, so the table's CREATE statement is edited in
-- sqlite_schema, SQLite's documented procedure for such changes (lang_altertable.html, "Making Other Kinds Of Table
-- Schema Changes"), and the schema is reloaded. The check table below fails the migration if the edit did not apply,
-- and creating it also bumps the schema cookie, so open connections reload the schema too.

PRAGMA writable_schema = ON;

UPDATE sqlite_schema
SET sql = replace(sql,
    'CONSTRAINT libraries_content_known CHECK (content IN (''mixed'', ''films'', ''series''))',
    'CONSTRAINT libraries_content_known CHECK (content IN (''mixed'', ''films'', ''series'', ''homeVideos''))')
WHERE type = 'table' AND name = 'libraries';

PRAGMA writable_schema = RESET;

CREATE TABLE stratos_migration_check_0022 (applied INTEGER NOT NULL CHECK (applied = 1)) STRICT;
INSERT INTO stratos_migration_check_0022 (applied)
SELECT count(*) FROM sqlite_schema WHERE type = 'table' AND name = 'libraries' AND sql LIKE '%''homeVideos''%';
DROP TABLE stratos_migration_check_0022;

ALTER TABLE libraries ADD COLUMN owner_account_id TEXT NULL REFERENCES accounts (id) ON DELETE CASCADE
    CONSTRAINT libraries_owner_only_for_home_videos CHECK ((content = 'homeVideos') = (owner_account_id IS NOT NULL));

CREATE INDEX libraries_owner_account_idx ON libraries (owner_account_id) WHERE owner_account_id IS NOT NULL;

CREATE TABLE library_shares (
    library_id TEXT NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    account_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    CONSTRAINT library_shares_pkey PRIMARY KEY (library_id, account_id)
) STRICT;

CREATE INDEX library_shares_account_idx ON library_shares (account_id);
