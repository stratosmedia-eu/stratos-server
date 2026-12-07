-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUTH-02.4, the same change as the PostgreSQL provider's 0010: every profile has its own PIN key (DECISIONS.md
-- D-16), stored wrapped with the server's data protection.
--
-- PINs hashed before this migration used a key derived from the server identity and cannot be checked any more.
-- No endpoint could set a PIN before this migration, so the reset below finds nothing on a real server.
-- SQLite cannot add a table constraint in place, so both rules are column constraints of the new column; they have
-- the PostgreSQL names.

UPDATE profiles SET pin_hash = NULL WHERE pin_hash IS NOT NULL;

ALTER TABLE profiles ADD COLUMN pin_key TEXT NULL
    CONSTRAINT profiles_pin_key_not_empty CHECK (pin_key <> '')
    CONSTRAINT profiles_pin_needs_key CHECK (pin_hash IS NULL OR pin_key IS NOT NULL);
