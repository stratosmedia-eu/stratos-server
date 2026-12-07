-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PROF-02.1 (DECISIONS.md D-13): rating groups. A group belongs to one account and has an age cap (years, the scale of
-- content_ratings.minimum_age; NULL = no cap), a policy for unrated items ('hide' or 'allow'), and a list of libraries its
-- profiles never see. A profile is in at most one group, through the profiles.rating_group_id that 0004 already has;
-- this migration adds its foreign key. The same number and name as the SQLite provider's 0043.

CREATE TABLE rating_groups (
    id             uuid        PRIMARY KEY,
    account_id     uuid        NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    name           text        NOT NULL,
    max_min_age    integer     NULL,
    unrated_policy text        NOT NULL,
    created_at     timestamptz NOT NULL,
    updated_at     timestamptz NOT NULL,
    CONSTRAINT rating_groups_name_not_empty CHECK (name <> ''),
    CONSTRAINT rating_groups_max_min_age_in_range CHECK (max_min_age BETWEEN 0 AND 21),
    CONSTRAINT rating_groups_unrated_policy_known CHECK (unrated_policy IN ('hide', 'allow')),
    CONSTRAINT rating_groups_updated_not_before_created CHECK (updated_at >= created_at)
);

-- Every read of the API starts from the account.
CREATE INDEX rating_groups_account_id_idx ON rating_groups (account_id);

CREATE TABLE rating_group_libraries (
    rating_group_id uuid NOT NULL REFERENCES rating_groups (id) ON DELETE CASCADE,
    library_id      uuid NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    CONSTRAINT rating_group_libraries_pkey PRIMARY KEY (rating_group_id, library_id)
);

-- The cascade when a library is deleted.
CREATE INDEX rating_group_libraries_library_id_idx ON rating_group_libraries (library_id);

-- No group existed before this migration, so a value in profiles.rating_group_id points at nothing; it restricted
-- nobody (no rule read it), so clearing it keeps every profile as unrestricted as it was.
UPDATE profiles SET rating_group_id = NULL WHERE rating_group_id IS NOT NULL;

-- Deleting a group leaves its profiles in no group.
ALTER TABLE profiles
    ADD CONSTRAINT profiles_rating_group_id_fkey FOREIGN KEY (rating_group_id) REFERENCES rating_groups (id) ON DELETE SET NULL;

CREATE INDEX profiles_rating_group_id_idx ON profiles (rating_group_id);
