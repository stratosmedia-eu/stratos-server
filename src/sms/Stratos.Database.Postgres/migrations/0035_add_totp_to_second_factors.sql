-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- 2FA-01 (D-34), the same change as the SQLite provider's 0035: what an authenticator app (kind 'totp') needs.
--  * secret: the TOTP secret encrypted by the server (ASP.NET Data Protection); never the plain secret.
--  * last_used_step: the 30-second step of the last accepted code (last_used_at is from SEAMS-01); a code of that step or an earlier one
--    is refused, so every code works once (replay guard).
--  * one authenticator app per account.

ALTER TABLE second_factors ADD COLUMN secret bytea NULL;
ALTER TABLE second_factors ADD COLUMN last_used_step bigint NULL;

CREATE UNIQUE INDEX second_factors_one_totp ON second_factors (account_id) WHERE kind = 'totp';
