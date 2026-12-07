-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-05.3, the same change as the PostgreSQL provider's 0018: search by part of a title. PostgreSQL has a trigram index;
-- here an FTS5 table with the trigram tokenizer does the same job. It is an external-content index over media_items.title
-- (no copy of the titles), joined by rowid, and kept current by the three triggers below. The application never
-- runs VACUUM, which is the one thing that could renumber the implicit rowids. A term shorter than three characters
-- has no trigram, so the query uses LIKE for it.

CREATE VIRTUAL TABLE media_items_title_fts USING fts5 (title, content = 'media_items', content_rowid = 'rowid', tokenize = 'trigram');

INSERT INTO media_items_title_fts (media_items_title_fts) VALUES ('rebuild');

CREATE TRIGGER media_items_title_fts_insert AFTER INSERT ON media_items BEGIN
    INSERT INTO media_items_title_fts (rowid, title) VALUES (new.rowid, new.title);
END;

CREATE TRIGGER media_items_title_fts_delete AFTER DELETE ON media_items BEGIN
    INSERT INTO media_items_title_fts (media_items_title_fts, rowid, title) VALUES ('delete', old.rowid, old.title);
END;

CREATE TRIGGER media_items_title_fts_update AFTER UPDATE OF title ON media_items BEGIN
    INSERT INTO media_items_title_fts (media_items_title_fts, rowid, title) VALUES ('delete', old.rowid, old.title);
    INSERT INTO media_items_title_fts (rowid, title) VALUES (new.rowid, new.title);
END;
