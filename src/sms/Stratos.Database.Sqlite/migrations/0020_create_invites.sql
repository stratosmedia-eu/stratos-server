-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PROF-01, the same change as the PostgreSQL provider's 0020: invites (code stored as a SHA-256 hash, single use, rows
-- kept as the audit record) and the libraries of a guest invite.

CREATE TABLE invites (
    id                     TEXT    NOT NULL PRIMARY KEY,
    code_hash              BLOB    NOT NULL,
    is_household           INTEGER NOT NULL,
    all_libraries          INTEGER NOT NULL,
    max_concurrent_streams INTEGER NOT NULL,
    allows_remote_sign_in  INTEGER NOT NULL,
    note                   TEXT    NULL,
    created_by             TEXT    NULL REFERENCES accounts (id) ON DELETE SET NULL,
    created_at             TEXT    NOT NULL,
    expires_at             TEXT    NOT NULL,
    redeemed_at            TEXT    NULL,
    redeemed_account_id    TEXT    NULL REFERENCES accounts (id) ON DELETE SET NULL,
    revoked_at             TEXT    NULL,
    CONSTRAINT invites_is_household_is_boolean CHECK (is_household IN (0, 1)),
    CONSTRAINT invites_all_libraries_is_boolean CHECK (all_libraries IN (0, 1)),
    CONSTRAINT invites_allows_remote_sign_in_is_boolean CHECK (allows_remote_sign_in IN (0, 1)),
    CONSTRAINT invites_max_concurrent_streams_range CHECK (max_concurrent_streams BETWEEN 0 AND 100),
    CONSTRAINT invites_note_length CHECK (note IS NULL OR length(note) BETWEEN 1 AND 200),
    CONSTRAINT invites_expires_after_created CHECK (expires_at > created_at)
) STRICT;

CREATE UNIQUE INDEX invites_code_hash_key ON invites (code_hash);
CREATE INDEX invites_created_at_idx ON invites (created_at);

CREATE TABLE invite_libraries (
    invite_id  TEXT NOT NULL REFERENCES invites (id) ON DELETE CASCADE,
    library_id TEXT NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    CONSTRAINT invite_libraries_pkey PRIMARY KEY (invite_id, library_id)
) STRICT;

CREATE INDEX invite_libraries_library_id_idx ON invite_libraries (library_id);
