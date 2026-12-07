-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- Refresh tokens (security.md, AUTH-04). Only a hash of the token is stored. Tokens rotate:
-- each use replaces the token with a new one of the same family, and using a rotated token again
-- revokes the whole family.

CREATE TABLE refresh_tokens (
    id         TEXT NOT NULL PRIMARY KEY,
    -- One sign-in on one device. Every token it is rotated into keeps the family.
    family_id  TEXT NOT NULL,
    account_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    token_hash BLOB NOT NULL,
    created_at TEXT NOT NULL,
    expires_at TEXT NOT NULL,
    -- Set when the token was exchanged for its successor.
    rotated_at TEXT NULL,
    -- Set on logout or when reuse of a rotated token was detected.
    revoked_at TEXT NULL,
    CONSTRAINT refresh_tokens_expires_after_created CHECK (expires_at > created_at)
) STRICT;

CREATE UNIQUE INDEX refresh_tokens_token_hash_key ON refresh_tokens (token_hash);
CREATE INDEX refresh_tokens_family_id_idx ON refresh_tokens (family_id);
CREATE INDEX refresh_tokens_account_id_idx ON refresh_tokens (account_id);
