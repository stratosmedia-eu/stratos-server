-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- GAPS #101: an item whose metadata lookup found nothing is tried again later. lookup_attempts counts the lookups that
-- found nothing (0 once the item matched); lookup_retry_at is when the next one is due (NULL: no retry planned, because
-- the item matched or reached the cap). The scan puts a due item back at the 'fetchingMetadata' stage.

ALTER TABLE media_item_files ADD COLUMN lookup_attempts integer NOT NULL DEFAULT 0;
ALTER TABLE media_item_files ADD COLUMN lookup_retry_at timestamptz NULL;
ALTER TABLE media_item_files ADD CONSTRAINT media_item_files_lookup_attempts_not_negative CHECK (lookup_attempts >= 0);

CREATE INDEX media_item_files_lookup_retry_idx ON media_item_files (lookup_retry_at) WHERE lookup_retry_at IS NOT NULL;
