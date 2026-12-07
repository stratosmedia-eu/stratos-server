-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUTH-05, the same change as the PostgreSQL provider's 0012: an account sees every library (all_libraries) or the
-- ones listed in account_libraries. Existing server-admin and household accounts get "all".

ALTER TABLE accounts ADD COLUMN all_libraries INTEGER NOT NULL DEFAULT 0
    CONSTRAINT accounts_all_libraries_is_boolean CHECK (all_libraries IN (0, 1));
UPDATE accounts SET all_libraries = 1 WHERE is_server_admin = 1 OR is_household = 1;

CREATE TABLE account_libraries (
    account_id TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    library_id TEXT NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    CONSTRAINT account_libraries_pkey PRIMARY KEY (account_id, library_id)
) STRICT;

CREATE INDEX account_libraries_library_id_idx ON account_libraries (library_id);
