-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PROF-01 (DECISIONS.md D-14, D-16): invites. The server admin creates one; whoever redeems it gets an account of their
-- own (household or guest) with the limits and library access the admin chose.
--  * code_hash: SHA-256 of the normalized code; the code itself is shown once and never stored.
--  * Single use: redeemed_at / redeemed_account_id are set in the same transaction that creates the account.
--  * Rows stay after use, expiry or revocation: they are the audit record (who invited, when, who joined).
--  * invite_libraries: the libraries of a guest invite; a household invite has all_libraries.

CREATE TABLE invites (
    id                     uuid        NOT NULL PRIMARY KEY,
    code_hash              bytea       NOT NULL,
    is_household           boolean     NOT NULL,
    all_libraries          boolean     NOT NULL,
    max_concurrent_streams integer     NOT NULL,
    allows_remote_sign_in  boolean     NOT NULL,
    note                   text        NULL,
    created_by             uuid        NULL REFERENCES accounts (id) ON DELETE SET NULL,
    created_at             timestamptz NOT NULL,
    expires_at             timestamptz NOT NULL,
    redeemed_at            timestamptz NULL,
    redeemed_account_id    uuid        NULL REFERENCES accounts (id) ON DELETE SET NULL,
    revoked_at             timestamptz NULL,
    CONSTRAINT invites_code_hash_key UNIQUE (code_hash),
    CONSTRAINT invites_max_concurrent_streams_range CHECK (max_concurrent_streams BETWEEN 0 AND 100),
    CONSTRAINT invites_note_length CHECK (note IS NULL OR char_length(note) BETWEEN 1 AND 200),
    CONSTRAINT invites_expires_after_created CHECK (expires_at > created_at)
);

CREATE INDEX invites_created_at_idx ON invites (created_at);

CREATE TABLE invite_libraries (
    invite_id  uuid NOT NULL REFERENCES invites (id) ON DELETE CASCADE,
    library_id uuid NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    CONSTRAINT invite_libraries_pkey PRIMARY KEY (invite_id, library_id)
);

CREATE INDEX invite_libraries_library_id_idx ON invite_libraries (library_id);
