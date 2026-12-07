-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- GAPS #50, the same change as the PostgreSQL provider's 0016: what a library holds (films, series or mixed; GLOSSARY:
-- library content). Existing libraries stay 'mixed'. Only a video library can be films or series.

ALTER TABLE libraries ADD COLUMN content TEXT NOT NULL DEFAULT 'mixed'
    CONSTRAINT libraries_content_known CHECK (content IN ('mixed', 'films', 'series'))
    CONSTRAINT libraries_content_only_video CHECK (content = 'mixed' OR media_type = 'video');
