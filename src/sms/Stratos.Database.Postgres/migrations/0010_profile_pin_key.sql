-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUTH-02.4 (DECISIONS.md D-16, owner 2026-10-13): every profile has its own PIN key, so that a PIN is set once for
-- every server of a household and a profile keeps its PIN when it moves to another account (D-14). The column holds
-- the key wrapped with the server's data protection, never the plain key.
--
-- PINs hashed before this migration used a key derived from the server identity and cannot be checked any more.
-- No endpoint could set a PIN before this migration, so the reset below finds nothing on a real server.

UPDATE profiles SET pin_hash = NULL WHERE pin_hash IS NOT NULL;

ALTER TABLE profiles ADD COLUMN pin_key text NULL;
ALTER TABLE profiles ADD CONSTRAINT profiles_pin_key_not_empty CHECK (pin_key <> '');
ALTER TABLE profiles ADD CONSTRAINT profiles_pin_needs_key CHECK (pin_hash IS NULL OR pin_key IS NOT NULL);
