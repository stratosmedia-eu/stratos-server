-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-02: an image may be 'embedded': a picture inside a media file (an album cover in a FLAC or MP3 file). Like a
-- 'local' image it has a root, and its location is the path of the media file below that root; the picture is read out
-- of the file when the image is served.

ALTER TABLE media_item_images DROP CONSTRAINT media_item_images_source_known;
ALTER TABLE media_item_images DROP CONSTRAINT media_item_images_root_for_local;
ALTER TABLE media_item_images ADD CONSTRAINT media_item_images_source_known CHECK (source IN ('local', 'remote', 'embedded'));
ALTER TABLE media_item_images ADD CONSTRAINT media_item_images_root_for_local CHECK ((source IN ('local', 'embedded')) = (root_id IS NOT NULL));
