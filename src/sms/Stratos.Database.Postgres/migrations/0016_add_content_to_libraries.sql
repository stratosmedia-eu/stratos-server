-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- GAPS #50: what a library holds (GLOSSARY: library content). A video library is 'films', 'series' or 'mixed'; the item
-- resolver reads the setting so that a film named like an episode is not made a series. Existing libraries stay 'mixed'
-- (what they did before). Only a video library can be films or series.

ALTER TABLE libraries
    ADD COLUMN content text NOT NULL DEFAULT 'mixed',
    ADD CONSTRAINT libraries_content_known CHECK (content IN ('mixed', 'films', 'series')),
    ADD CONSTRAINT libraries_content_only_video CHECK (content = 'mixed' OR media_type = 'video');
