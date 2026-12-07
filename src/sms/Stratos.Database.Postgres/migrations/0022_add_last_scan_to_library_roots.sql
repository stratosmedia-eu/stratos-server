-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- GAPS #49: when the last scan of a whole root finished, so that the scan schedule survives a restart (a server restarted
-- more often than the scan interval would otherwise never run its periodic scans). NULL until the root was scanned.

ALTER TABLE library_roots ADD COLUMN last_scan_at timestamptz NULL;
