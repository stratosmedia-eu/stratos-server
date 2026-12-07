-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- SEAMS-01, the same changes as the SQLite provider's 0032: columns and tables the owner's later features need
-- (OWNER-REQ-MAP §3), added now while it is cheap. Every new column is NULL and nothing reads it yet; the cards that use
-- them fill and read them.
--  * playback_states: hidden_at and watchlist_at (the profile removed the item from its rows, or saved it for later) and
--    personal_rating (0-100, any scale maps onto it).
--  * media_items.leaving_at: when the item leaves the server ("leaving soon").
--  * media_item_files: version_kind (cut or edition, the scanner's words) and version_language (BCP 47 tag of a dub).
--  * collections.parent_collection_id: the collection this one is nested in; deleting the parent keeps the child.
--  * devices.default_profile_id: the profile a device opens with; deleting the profile clears it.
--  * preferences: one value per scope (server, account, profile) and key, for the defaults chain server -> account ->
--    profile. scope_id is NULL for the server scope. value is the setting's own text (JSON where it is a list).
--  * second_factors: an account's second sign-in factors. kind is a name ('totp', 'passkey', ...); the enum lives in
--    code and the card that adds a kind adds no migration.

ALTER TABLE playback_states ADD COLUMN hidden_at timestamptz NULL;
ALTER TABLE playback_states ADD COLUMN watchlist_at timestamptz NULL;
ALTER TABLE playback_states ADD COLUMN personal_rating smallint NULL
    CONSTRAINT playback_states_personal_rating_range CHECK (personal_rating BETWEEN 0 AND 100);

ALTER TABLE media_items ADD COLUMN leaving_at timestamptz NULL;

ALTER TABLE media_item_files ADD COLUMN version_kind text NULL
    CONSTRAINT media_item_files_version_kind_not_empty CHECK (version_kind <> '');
ALTER TABLE media_item_files ADD COLUMN version_language text NULL
    CONSTRAINT media_item_files_version_language_not_empty CHECK (version_language <> '');

ALTER TABLE collections ADD COLUMN parent_collection_id uuid NULL REFERENCES collections (id) ON DELETE SET NULL;

CREATE INDEX collections_parent_idx ON collections (parent_collection_id) WHERE parent_collection_id IS NOT NULL;

ALTER TABLE devices ADD COLUMN default_profile_id uuid NULL REFERENCES profiles (id) ON DELETE SET NULL;

CREATE TABLE preferences (
    id         uuid PRIMARY KEY,
    scope      text NOT NULL,
    scope_id   uuid NULL,
    key        text NOT NULL,
    value      text NOT NULL,
    updated_at timestamptz NOT NULL,
    CONSTRAINT preferences_scope_known CHECK (scope IN ('server', 'account', 'profile')),
    CONSTRAINT preferences_scope_id_for_scope CHECK ((scope = 'server') = (scope_id IS NULL)),
    CONSTRAINT preferences_key_length CHECK (length(key) BETWEEN 1 AND 200),
    CONSTRAINT preferences_value_length CHECK (length(value) <= 10000)
);

CREATE UNIQUE INDEX preferences_scope_key ON preferences (scope, scope_id, key) WHERE scope_id IS NOT NULL;

CREATE UNIQUE INDEX preferences_server_key ON preferences (key) WHERE scope_id IS NULL;

CREATE TABLE second_factors (
    id           uuid PRIMARY KEY,
    account_id   uuid NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    kind         text NOT NULL,
    created_at   timestamptz NOT NULL,
    last_used_at timestamptz NULL,
    CONSTRAINT second_factors_kind_length CHECK (length(kind) BETWEEN 1 AND 50)
);

CREATE INDEX second_factors_account_id_idx ON second_factors (account_id);
