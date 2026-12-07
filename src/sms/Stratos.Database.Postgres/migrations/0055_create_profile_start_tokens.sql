-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- GAPS #126: the start token of a device sign-in, which opens the profile the device starts in (PROF-11) without its
-- PIN. The PIN is checked once when the token is issued; the device keeps the token instead of the PIN. One row per
-- sign-in (a device has at most one start profile per server). Only the SHA-256 hash of the token is stored. The token
-- ends with its sign-in (it is only read while the sign-in is active, and goes with it), with the profile, and when the
-- profile's PIN or account-admin right changes (the application deletes the rows of the profile).

CREATE TABLE profile_start_tokens (
    sign_in_id uuid        PRIMARY KEY REFERENCES sign_ins (id) ON DELETE CASCADE,
    profile_id uuid        NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    token_hash bytea       NOT NULL,
    -- SHA-256 of the profile's PIN hash and account-admin right when the token was issued: it counts only while they are the same.
    profile_stamp bytea    NOT NULL,
    created_at timestamptz NOT NULL
);

-- Removing every token of a profile when its PIN changes.
CREATE INDEX profile_start_tokens_profile_id_idx ON profile_start_tokens (profile_id);
