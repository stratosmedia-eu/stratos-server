-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- SSM-08.3 the server's owner: exactly one account, locked against deletion, handed over only by a transfer.
-- Servers that exist already: the oldest server admin (the account the setup created) becomes the owner.

ALTER TABLE accounts ADD COLUMN is_owner boolean NOT NULL DEFAULT false;

UPDATE accounts SET is_owner = true
WHERE id = (SELECT id FROM accounts WHERE is_server_admin ORDER BY created_at, id LIMIT 1);

CREATE UNIQUE INDEX accounts_one_owner ON accounts (is_owner) WHERE is_owner;
