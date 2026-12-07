-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- Accounts and profiles (GLOSSARY: account, profile, household profile ID; DECISIONS.md D-13, D-14).
-- An account is a household; a profile is one viewer in it.

CREATE TABLE accounts (
    id                     uuid        PRIMARY KEY,
    -- Lower-cased by the domain, so the plain unique constraint is case-insensitive.
    email                  text        NOT NULL,
    -- An Argon2id hash with its parameters (security.md). Never a password.
    password_hash          text        NOT NULL,
    is_server_admin        boolean     NOT NULL,
    max_concurrent_streams integer     NOT NULL,
    -- ISO 3166-1 alpha-2. NULL means the server default from server_settings (D-13).
    rating_country         text        NULL,
    created_at             timestamptz NOT NULL,
    updated_at             timestamptz NOT NULL,
    -- AccountErrors.EmailTaken.
    CONSTRAINT accounts_email_key UNIQUE (email),
    CONSTRAINT accounts_email_not_empty CHECK (email <> ''),
    CONSTRAINT accounts_password_hash_not_empty CHECK (password_hash <> ''),
    CONSTRAINT accounts_max_concurrent_streams_positive CHECK (max_concurrent_streams >= 1),
    CONSTRAINT accounts_rating_country_is_code CHECK (rating_country ~ '^[A-Z]{2}$'),
    CONSTRAINT accounts_updated_not_before_created CHECK (updated_at >= created_at)
);

CREATE TABLE profiles (
    id                   uuid        PRIMARY KEY,
    account_id           uuid        NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    -- The portable ID that links the same profile across servers (D-14). The client supplies it.
    household_profile_id uuid        NOT NULL,
    name                 text        NOT NULL,
    -- A hash of the PIN, or NULL when the profile has none.
    pin_hash             text        NULL,
    is_account_admin     boolean     NOT NULL,
    is_kid               boolean     NOT NULL,
    -- The rating group of the profile (D-13); NULL means unrestricted. The rating_groups table and
    -- this column's foreign key arrive with the PROF epic.
    rating_group_id      uuid        NULL,
    created_at           timestamptz NOT NULL,
    updated_at           timestamptz NOT NULL,
    CONSTRAINT profiles_household_profile_key UNIQUE (account_id, household_profile_id),
    CONSTRAINT profiles_name_not_empty CHECK (name <> ''),
    CONSTRAINT profiles_pin_hash_not_empty CHECK (pin_hash <> ''),
    CONSTRAINT profiles_kid_is_not_admin CHECK (NOT (is_kid AND is_account_admin)),
    CONSTRAINT profiles_updated_not_before_created CHECK (updated_at >= created_at)
);

-- A profile name is unique inside its account, whatever its casing (ProfileErrors.NameTaken).
CREATE UNIQUE INDEX profiles_name_key ON profiles (account_id, lower(name));
