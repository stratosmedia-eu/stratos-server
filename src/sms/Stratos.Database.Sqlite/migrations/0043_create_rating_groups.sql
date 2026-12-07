-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PROF-02.1 (DECISIONS.md D-13), the same number and name as the PostgreSQL provider's 0043: rating groups. A group
-- belongs to one account and has an age cap (years, the scale of content_ratings.minimum_age; NULL = no cap), a policy
-- for unrated items ('hide' or 'allow'), and a list of libraries its profiles never see. A profile is in at most one
-- group, through the profiles.rating_group_id that 0004 already has.
--
-- PostgreSQL adds a foreign key to that column. SQLite cannot add one to an existing table, and rebuilding profiles
-- would run the ON DELETE CASCADE of every table that points at it (README "A constraint cannot be changed in place"),
-- which is not harmless now that profiles have history. The two triggers below keep the same two rules instead: a profile
-- can only point at a group that exists, and deleting a group leaves its profiles in no group.

CREATE TABLE rating_groups (
    id             TEXT    NOT NULL PRIMARY KEY,
    account_id     TEXT    NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    name           TEXT    NOT NULL,
    max_min_age    INTEGER NULL,
    unrated_policy TEXT    NOT NULL,
    created_at     TEXT    NOT NULL,
    updated_at     TEXT    NOT NULL,
    CONSTRAINT rating_groups_name_not_empty CHECK (name <> ''),
    CONSTRAINT rating_groups_max_min_age_in_range CHECK (max_min_age BETWEEN 0 AND 21),
    CONSTRAINT rating_groups_unrated_policy_known CHECK (unrated_policy IN ('hide', 'allow')),
    CONSTRAINT rating_groups_updated_not_before_created CHECK (updated_at >= created_at)
) STRICT;

-- Every read of the API starts from the account.
CREATE INDEX rating_groups_account_id_idx ON rating_groups (account_id);

CREATE TABLE rating_group_libraries (
    rating_group_id TEXT NOT NULL REFERENCES rating_groups (id) ON DELETE CASCADE,
    library_id      TEXT NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    CONSTRAINT rating_group_libraries_pkey PRIMARY KEY (rating_group_id, library_id)
) STRICT;

-- The cascade when a library is deleted.
CREATE INDEX rating_group_libraries_library_id_idx ON rating_group_libraries (library_id);

-- No group existed before this migration, so a value in profiles.rating_group_id points at nothing; it restricted
-- nobody (no rule read it), so clearing it keeps every profile as unrestricted as it was.
UPDATE profiles SET rating_group_id = NULL WHERE rating_group_id IS NOT NULL;

CREATE INDEX profiles_rating_group_id_idx ON profiles (rating_group_id);

-- The foreign key of PostgreSQL's profiles_rating_group_id_fkey, as triggers.
CREATE TRIGGER profiles_rating_group_id_insert_check BEFORE INSERT ON profiles WHEN NEW.rating_group_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rating_groups WHERE id = NEW.rating_group_id) BEGIN
    SELECT RAISE(ABORT, 'FOREIGN KEY constraint failed: profiles_rating_group_id_fkey');
END;

CREATE TRIGGER profiles_rating_group_id_update_check BEFORE UPDATE OF rating_group_id ON profiles WHEN NEW.rating_group_id IS NOT NULL AND NOT EXISTS (SELECT 1 FROM rating_groups WHERE id = NEW.rating_group_id) BEGIN
    SELECT RAISE(ABORT, 'FOREIGN KEY constraint failed: profiles_rating_group_id_fkey');
END;

CREATE TRIGGER rating_groups_delete_clear_profiles AFTER DELETE ON rating_groups BEGIN
    UPDATE profiles SET rating_group_id = NULL WHERE rating_group_id = OLD.id;
END;
