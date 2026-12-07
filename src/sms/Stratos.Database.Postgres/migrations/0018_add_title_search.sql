-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-05.3: search by part of a title. A trigram index makes `lower(title) LIKE '%term%'` use an index instead of
-- reading every item (pg_trgm, a trusted extension: the database owner may create it). The query lower-cases both
-- sides, so the index is on lower(title). SQLite's 0018 does the same with an FTS5 trigram table.

CREATE EXTENSION IF NOT EXISTS pg_trgm;

CREATE INDEX media_items_title_trgm_idx ON media_items USING gin (lower(title) gin_trgm_ops);
