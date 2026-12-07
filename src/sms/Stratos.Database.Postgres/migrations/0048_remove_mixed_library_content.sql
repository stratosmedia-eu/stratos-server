-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- LIB-07.1: remove the pre-alpha Mixed choice. Existing rows are normalized to Films; the migration runner logs this
-- compatibility conversion. Non-video libraries keep the database placeholder 'films', hidden by the domain/API.

ALTER TABLE libraries DROP CONSTRAINT libraries_content_known;
ALTER TABLE libraries DROP CONSTRAINT libraries_content_only_video;

UPDATE libraries SET content = 'films' WHERE content = 'mixed';

ALTER TABLE libraries ADD CONSTRAINT libraries_content_known
    CHECK (content IN ('films', 'series', 'homeVideos'));
ALTER TABLE libraries ADD CONSTRAINT libraries_content_only_video
    CHECK (content = 'films' OR media_type = 'video');
ALTER TABLE libraries ALTER COLUMN content SET DEFAULT 'films';
