-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PHOTO-01: photos are the seventh media type ('photo'; the Photos plugin is off unless a server turns it on).

ALTER TABLE libraries DROP CONSTRAINT libraries_media_type_known;
ALTER TABLE libraries ADD CONSTRAINT libraries_media_type_known
    CHECK (media_type IN ('video', 'music', 'audiobook', 'podcast', 'ebook', 'comic', 'photo'));
