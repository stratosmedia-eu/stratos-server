-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- CAPI-37b: Jellyfin favourites and the native watchlist now share the same rows.

INSERT INTO profile_watchlist (profile_id, item_id, added_at)
SELECT profile_id, media_item_id, created_at
FROM profile_favorites
WHERE TRUE
ON CONFLICT (profile_id, item_id) DO NOTHING;

DROP TABLE profile_favorites;
