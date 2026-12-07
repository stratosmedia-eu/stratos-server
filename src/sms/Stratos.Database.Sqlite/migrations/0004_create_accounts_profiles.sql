-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- Accounts and profiles (GLOSSARY: account, profile, household profile ID; DECISIONS.md D-13, D-14).
-- An account is a household; a profile is one viewer in it.

CREATE TABLE accounts (
    id                     TEXT    NOT NULL PRIMARY KEY,
    -- Lower-cased by the domain, so the plain unique index is case-insensitive.
    email                  TEXT    NOT NULL,
    -- An Argon2id hash with its parameters (security.md). Never a password.
    password_hash          TEXT    NOT NULL,
    is_server_admin        INTEGER NOT NULL,
    max_concurrent_streams INTEGER NOT NULL,
    -- ISO 3166-1 alpha-2. NULL means the server default from server_settings (D-13).
    rating_country         TEXT    NULL,
    created_at             TEXT    NOT NULL,
    updated_at             TEXT    NOT NULL,
    CONSTRAINT accounts_email_not_empty CHECK (email <> ''),
    CONSTRAINT accounts_password_hash_not_empty CHECK (password_hash <> ''),
    CONSTRAINT accounts_is_server_admin_is_boolean CHECK (is_server_admin IN (0, 1)),
    CONSTRAINT accounts_max_concurrent_streams_positive CHECK (max_concurrent_streams >= 1),
    CONSTRAINT accounts_rating_country_is_code CHECK (rating_country GLOB '[A-Z][A-Z]'),
    CONSTRAINT accounts_updated_not_before_created CHECK (updated_at >= created_at)
) STRICT;

-- AccountErrors.EmailTaken.
CREATE UNIQUE INDEX accounts_email_key ON accounts (email);

CREATE TABLE profiles (
    id                   TEXT    NOT NULL PRIMARY KEY,
    account_id           TEXT    NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    -- The portable ID that links the same profile across servers (D-14). The client supplies it.
    household_profile_id TEXT    NOT NULL,
    name                 TEXT    NOT NULL,
    -- A hash of the PIN, or NULL when the profile has none.
    pin_hash             TEXT    NULL,
    is_account_admin     INTEGER NOT NULL,
    is_kid               INTEGER NOT NULL,
    -- The rating group of the profile (D-13); NULL means unrestricted. The rating_groups table and
    -- this column's foreign key arrive with the PROF epic.
    rating_group_id      TEXT    NULL,
    created_at           TEXT    NOT NULL,
    updated_at           TEXT    NOT NULL,
    CONSTRAINT profiles_name_not_empty CHECK (name <> ''),
    CONSTRAINT profiles_pin_hash_not_empty CHECK (pin_hash <> ''),
    CONSTRAINT profiles_is_account_admin_is_boolean CHECK (is_account_admin IN (0, 1)),
    CONSTRAINT profiles_is_kid_is_boolean CHECK (is_kid IN (0, 1)),
    CONSTRAINT profiles_kid_is_not_admin CHECK (NOT (is_kid AND is_account_admin)),
    CONSTRAINT profiles_updated_not_before_created CHECK (updated_at >= created_at)
) STRICT;

CREATE UNIQUE INDEX profiles_household_profile_key ON profiles (account_id, household_profile_id);

-- A profile name is unique inside its account, whatever its casing (ProfileErrors.NameTaken).
CREATE UNIQUE INDEX profiles_name_key ON profiles (account_id, stratos_lower(name));
