-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- ORB-03, the same change as the PostgreSQL provider's 0026: the keys a third-party store's catalog was signed with
-- when it was added (comma-separated raw public keys, base64url). SQLite adds the rule with the column.

ALTER TABLE package_stores ADD COLUMN public_keys TEXT NULL CHECK (is_official = 1 OR public_keys IS NOT NULL);
