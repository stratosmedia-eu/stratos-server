-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- GAPS #126, the same changes as the PostgreSQL provider's 0055: the start token of a device sign-in, which opens the
-- profile the device starts in (PROF-11) without its PIN. The PIN is checked once when the token is issued; the device
-- keeps the token instead of the PIN. One row per sign-in. Only the SHA-256 hash of the token is stored. The token ends
-- with its sign-in, with the profile, and when the profile's PIN or account-admin right changes.

CREATE TABLE profile_start_tokens (
    sign_in_id TEXT NOT NULL PRIMARY KEY REFERENCES sign_ins (id) ON DELETE CASCADE,
    profile_id TEXT NOT NULL REFERENCES profiles (id) ON DELETE CASCADE,
    token_hash BLOB NOT NULL,
    profile_stamp BLOB NOT NULL,
    created_at TEXT NOT NULL
) STRICT;

-- Removing every token of a profile when its PIN changes.
CREATE INDEX profile_start_tokens_profile_id_idx ON profile_start_tokens (profile_id);
