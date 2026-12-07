-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- ORB-03 (DECISIONS.md D-05): the keys a third-party store's catalog was signed with when the admin added it. Later
-- catalogs of that store must be signed by one of them. The official store has none here: its keys are pinned in the
-- server. Comma-separated raw public keys, base64url.

ALTER TABLE package_stores ADD COLUMN public_keys text NULL;
ALTER TABLE package_stores ADD CONSTRAINT package_stores_third_party_has_keys CHECK (is_official OR public_keys IS NOT NULL);
