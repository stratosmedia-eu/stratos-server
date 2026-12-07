-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- GAPS #49, the same change as the PostgreSQL provider's 0022: when the last scan of a whole root finished, so that the
-- scan schedule survives a restart. NULL until the root was scanned. UTC text like every timestamp (README.md).

ALTER TABLE library_roots ADD COLUMN last_scan_at TEXT NULL;
