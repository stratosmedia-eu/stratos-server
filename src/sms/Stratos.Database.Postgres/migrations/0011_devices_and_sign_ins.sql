-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUTH-04 (DECISIONS.md D-16): the devices an account signs in from, and its sign-ins.
--  * devices: one row per account and app install. device_id is the install's own Device ID (D-20), which the
--    client sends; the same install signed in to two accounts has two rows.
--  * sign_ins: one sign-in of an account on one device. Its id is the access token's "sid" and the family of its
--    refresh tokens. expires_at is the absolute end (180 days for a native sign-in), whatever the rotations do.
--  * refresh_tokens: each token now belongs to a sign-in, and a rotated token points at the token that replaced it.
--
-- No endpoint could create a refresh token before this migration, so the new foreign key finds no rows to check.

CREATE TABLE devices (
    account_id     uuid        NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    device_id      uuid        NOT NULL,
    name           text        NOT NULL,
    client         text        NOT NULL,
    client_version text        NOT NULL,
    created_at     timestamptz NOT NULL,
    last_seen_at   timestamptz NOT NULL,
    CONSTRAINT devices_pkey PRIMARY KEY (account_id, device_id),
    CONSTRAINT devices_name_not_empty CHECK (name <> ''),
    CONSTRAINT devices_client_not_empty CHECK (client <> ''),
    CONSTRAINT devices_client_version_not_empty CHECK (client_version <> '')
);

CREATE TABLE sign_ins (
    id           uuid        PRIMARY KEY,
    account_id   uuid        NOT NULL,
    device_id    uuid        NOT NULL,
    -- The profile the device has chosen, or NULL before it chose one.
    profile_id   uuid        NULL REFERENCES profiles (id) ON DELETE SET NULL,
    -- 'native' (access and refresh tokens) or 'compat' (one opaque token, Jellyfin-compatible API).
    kind         text        NOT NULL,
    created_at   timestamptz NOT NULL,
    expires_at   timestamptz NOT NULL,
    last_used_at timestamptz NOT NULL,
    -- Set on sign-out, when the device is removed, or when reuse of a rotated refresh token was detected.
    revoked_at   timestamptz NULL,
    CONSTRAINT sign_ins_device_fkey FOREIGN KEY (account_id, device_id) REFERENCES devices (account_id, device_id) ON DELETE CASCADE,
    CONSTRAINT sign_ins_kind_known CHECK (kind IN ('native', 'compat')),
    CONSTRAINT sign_ins_expires_after_created CHECK (expires_at > created_at)
);

CREATE INDEX sign_ins_account_id_idx ON sign_ins (account_id);

ALTER TABLE refresh_tokens ADD COLUMN replaced_by_id uuid NULL;
ALTER TABLE refresh_tokens ADD CONSTRAINT refresh_tokens_family_fkey FOREIGN KEY (family_id) REFERENCES sign_ins (id) ON DELETE CASCADE;
