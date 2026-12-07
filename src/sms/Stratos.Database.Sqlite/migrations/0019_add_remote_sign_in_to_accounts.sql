-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- NET1-04, the same change as the PostgreSQL provider's 0019: whether an account may sign in from outside the home
-- network when remote sign-in is limited to selected accounts. Off for every account; the setting is off by default.

ALTER TABLE accounts ADD COLUMN allows_remote_sign_in INTEGER NOT NULL DEFAULT 0
    CONSTRAINT accounts_allows_remote_sign_in_is_boolean CHECK (allows_remote_sign_in IN (0, 1));
