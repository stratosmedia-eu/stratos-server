-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- HOMEVID-01: home-video libraries (library content 'homeVideos'), private to the account that owns them.
--  * owner_account_id: set exactly for a home-video library. Deleting the account deletes its home-video libraries
--    (they are its own recordings, seen by nobody else).
--  * library_shares: the accounts besides the owner whose profiles may see a home-video library. The visibility filter
--    (Visibility.cs) reads only these for such a library: all_libraries and account_libraries do not count, so neither a
--    household account nor an invite sees it by default.

ALTER TABLE libraries DROP CONSTRAINT libraries_content_known;
ALTER TABLE libraries ADD CONSTRAINT libraries_content_known CHECK (content IN ('mixed', 'films', 'series', 'homeVideos'));

ALTER TABLE libraries ADD COLUMN owner_account_id uuid NULL REFERENCES accounts (id) ON DELETE CASCADE;
ALTER TABLE libraries ADD CONSTRAINT libraries_owner_only_for_home_videos
    CHECK ((content = 'homeVideos') = (owner_account_id IS NOT NULL));

CREATE INDEX libraries_owner_account_idx ON libraries (owner_account_id) WHERE owner_account_id IS NOT NULL;

CREATE TABLE library_shares (
    library_id uuid NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    account_id uuid NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    CONSTRAINT library_shares_pkey PRIMARY KEY (library_id, account_id)
);

CREATE INDEX library_shares_account_idx ON library_shares (account_id);
