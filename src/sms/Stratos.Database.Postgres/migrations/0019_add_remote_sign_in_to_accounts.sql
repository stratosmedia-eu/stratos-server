-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- NET1-04: whether an account may sign in from outside the home network when the server admin has limited remote
-- sign-in to selected accounts (Stratos:Security:RemoteSignIn:SelectedAccountsOnly). Off for every account, also the
-- existing ones: the setting itself is off by default, so nothing changes until the admin turns it on and ticks accounts.

ALTER TABLE accounts ADD COLUMN allows_remote_sign_in boolean NOT NULL DEFAULT false;
