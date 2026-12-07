-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- LIB-07.1: remove the pre-alpha Mixed choice. Existing rows are normalized to Films; the migration runner logs this
-- compatibility conversion. Non-video libraries keep the database placeholder 'films', hidden by the domain/API.
-- SQLite cannot alter CHECK constraints by rebuilding this parent table without deleting child rows, so use its
-- documented sqlite_schema edit pattern from migrations 0023 and 0024.

PRAGMA writable_schema = ON;

UPDATE sqlite_schema
SET sql = replace(
    replace(
        replace(sql,
            'content TEXT NOT NULL DEFAULT ''mixed''',
            'content TEXT NOT NULL DEFAULT ''films'''),
        'CONSTRAINT libraries_content_known CHECK (content IN (''mixed'', ''films'', ''series'', ''homeVideos''))',
        'CONSTRAINT libraries_content_known CHECK (content IN (''films'', ''series'', ''homeVideos''))'),
    'CONSTRAINT libraries_content_only_video CHECK (content = ''mixed'' OR media_type = ''video'')',
    'CONSTRAINT libraries_content_only_video CHECK (content = ''films'' OR media_type = ''video'')')
WHERE type = 'table' AND name = 'libraries';

PRAGMA writable_schema = RESET;

CREATE TABLE stratos_migration_check_0048 (applied INTEGER NOT NULL CHECK (applied = 1)) STRICT;
INSERT INTO stratos_migration_check_0048 (applied)
SELECT count(*) FROM sqlite_schema
WHERE type = 'table' AND name = 'libraries'
  AND sql LIKE '%''films'', ''series'', ''homeVideos''%'
  AND sql LIKE '%content = ''films'' OR media_type = ''video''%'
  AND sql LIKE '%content TEXT NOT NULL DEFAULT ''films''%'
  AND sql NOT LIKE '%''mixed''%';
DROP TABLE stratos_migration_check_0048;

UPDATE libraries SET content = 'films' WHERE content = 'mixed';
