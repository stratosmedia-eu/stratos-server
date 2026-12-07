-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUTH-05 (DECISIONS.md D-13, D-16): which libraries an account may see, the hard boundary of the visibility filter.
--  * all_libraries: every library, also those added later. The server owner's account and household accounts.
--  * account_libraries: the libraries a guest account may see, chosen by the server admin.
-- Accounts that exist already get "all" when they manage the server or are a household, as the setup and the account
-- creation set it from now on. The column keeps its default (false), as it must in SQLite: both providers behave alike.

ALTER TABLE accounts ADD COLUMN all_libraries boolean NOT NULL DEFAULT false;
UPDATE accounts SET all_libraries = true WHERE is_server_admin OR is_household;

CREATE TABLE account_libraries (
    account_id uuid NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    library_id uuid NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    CONSTRAINT account_libraries_pkey PRIMARY KEY (account_id, library_id)
);

CREATE INDEX account_libraries_library_id_idx ON account_libraries (library_id);
