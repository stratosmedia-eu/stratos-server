-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUTH-04, the same changes as the PostgreSQL provider's 0011: devices, sign-ins, and refresh tokens that belong to
-- a sign-in and point at their successor.
--
-- SQLite cannot add a foreign key to an existing table, so refresh_tokens is rebuilt. No endpoint could create a
-- refresh token before this migration and no table points at refresh_tokens, so the rebuild loses nothing; the
-- guard below stops the migration if that ever stops being true.

CREATE TEMP TABLE migration_guard (refresh_tokens_were_empty INTEGER NOT NULL CHECK (refresh_tokens_were_empty = 1));
INSERT INTO migration_guard SELECT CASE WHEN EXISTS (SELECT 1 FROM refresh_tokens) THEN 0 ELSE 1 END;
DROP TABLE migration_guard;

CREATE TABLE devices (
    account_id     TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    device_id      TEXT NOT NULL,
    name           TEXT NOT NULL,
    client         TEXT NOT NULL,
    client_version TEXT NOT NULL,
    created_at     TEXT NOT NULL,
    last_seen_at   TEXT NOT NULL,
    CONSTRAINT devices_pkey PRIMARY KEY (account_id, device_id),
    CONSTRAINT devices_name_not_empty CHECK (name <> ''),
    CONSTRAINT devices_client_not_empty CHECK (client <> ''),
    CONSTRAINT devices_client_version_not_empty CHECK (client_version <> '')
) STRICT;

CREATE TABLE sign_ins (
    id           TEXT NOT NULL PRIMARY KEY,
    account_id   TEXT NOT NULL,
    device_id    TEXT NOT NULL,
    profile_id   TEXT NULL REFERENCES profiles (id) ON DELETE SET NULL,
    kind         TEXT NOT NULL,
    created_at   TEXT NOT NULL,
    expires_at   TEXT NOT NULL,
    last_used_at TEXT NOT NULL,
    revoked_at   TEXT NULL,
    CONSTRAINT sign_ins_device_fkey FOREIGN KEY (account_id, device_id) REFERENCES devices (account_id, device_id) ON DELETE CASCADE,
    CONSTRAINT sign_ins_kind_known CHECK (kind IN ('native', 'compat')),
    CONSTRAINT sign_ins_expires_after_created CHECK (expires_at > created_at)
) STRICT;

CREATE INDEX sign_ins_account_id_idx ON sign_ins (account_id);

DROP TABLE refresh_tokens;

CREATE TABLE refresh_tokens (
    id             TEXT NOT NULL PRIMARY KEY,
    family_id      TEXT NOT NULL REFERENCES sign_ins (id) ON DELETE CASCADE,
    account_id     TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    token_hash     BLOB NOT NULL,
    created_at     TEXT NOT NULL,
    expires_at     TEXT NOT NULL,
    rotated_at     TEXT NULL,
    revoked_at     TEXT NULL,
    replaced_by_id TEXT NULL,
    CONSTRAINT refresh_tokens_expires_after_created CHECK (expires_at > created_at)
) STRICT;

CREATE UNIQUE INDEX refresh_tokens_token_hash_key ON refresh_tokens (token_hash);
CREATE INDEX refresh_tokens_family_id_idx ON refresh_tokens (family_id);
CREATE INDEX refresh_tokens_account_id_idx ON refresh_tokens (account_id);
