-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUTH-02 (DECISIONS.md D-16), the same changes as the PostgreSQL provider's 0009:
--  * a stream limit of 0 means "no limit" (the default in the domain is 5);
--  * an account can be a household account (invited with the "household" box ticked);
--  * a profile has a language of its own, or follows the server's;
--  * the tables of OpenID Connect sign-in, empty until AUTH-06.
--
-- SQLite cannot change a CHECK, so accounts is rebuilt (README "A constraint cannot be changed in place").
-- Dropping the old table would run the ON DELETE CASCADE of the tables that point at it. That is harmless here
-- and only here: no account can exist before this migration (no endpoint creates one yet), so profiles,
-- refresh_tokens, and playback_states are empty on every database that reaches it. Later migrations must not
-- copy this shortcut once accounts exist.

-- A safety net for the claim above: if an account does exist, stop here with a failed CHECK instead of letting
-- the rebuild delete its profiles.
CREATE TEMP TABLE migration_guard (accounts_were_empty INTEGER NOT NULL CHECK (accounts_were_empty = 1));
INSERT INTO migration_guard SELECT CASE WHEN EXISTS (SELECT 1 FROM accounts) THEN 0 ELSE 1 END;
DROP TABLE migration_guard;

PRAGMA defer_foreign_keys = ON;

CREATE TABLE accounts_new (
    id                     TEXT    NOT NULL PRIMARY KEY,
    email                  TEXT    NOT NULL,
    password_hash          TEXT    NOT NULL,
    is_server_admin        INTEGER NOT NULL,
    -- 0 means no limit (DECISIONS.md D-16).
    max_concurrent_streams INTEGER NOT NULL,
    is_household           INTEGER NOT NULL,
    rating_country         TEXT    NULL,
    created_at             TEXT    NOT NULL,
    updated_at             TEXT    NOT NULL,
    CONSTRAINT accounts_email_not_empty CHECK (email <> ''),
    CONSTRAINT accounts_password_hash_not_empty CHECK (password_hash <> ''),
    CONSTRAINT accounts_is_server_admin_is_boolean CHECK (is_server_admin IN (0, 1)),
    CONSTRAINT accounts_is_household_is_boolean CHECK (is_household IN (0, 1)),
    CONSTRAINT accounts_max_concurrent_streams_not_negative CHECK (max_concurrent_streams >= 0),
    CONSTRAINT accounts_rating_country_is_code CHECK (rating_country GLOB '[A-Z][A-Z]'),
    CONSTRAINT accounts_updated_not_before_created CHECK (updated_at >= created_at)
) STRICT;

INSERT INTO accounts_new (id, email, password_hash, is_server_admin, max_concurrent_streams, is_household, rating_country, created_at, updated_at)
SELECT id, email, password_hash, is_server_admin, max_concurrent_streams, 0, rating_country, created_at, updated_at FROM accounts;

DROP TABLE accounts;
ALTER TABLE accounts_new RENAME TO accounts;

-- AccountErrors.EmailTaken.
CREATE UNIQUE INDEX accounts_email_key ON accounts (email);

ALTER TABLE profiles ADD COLUMN language TEXT NULL CONSTRAINT profiles_language_not_empty CHECK (language <> '');

CREATE TABLE identity_providers (
    id                      TEXT    NOT NULL PRIMARY KEY,
    name                    TEXT    NOT NULL,
    issuer                  TEXT    NOT NULL,
    client_id               TEXT    NOT NULL,
    -- Protected with Data Protection (security.md). Never returned by the API, never logged.
    client_secret_protected TEXT    NULL,
    is_enabled              INTEGER NOT NULL,
    created_at              TEXT    NOT NULL,
    updated_at              TEXT    NOT NULL,
    CONSTRAINT identity_providers_name_not_empty CHECK (name <> ''),
    CONSTRAINT identity_providers_issuer_not_empty CHECK (issuer <> ''),
    CONSTRAINT identity_providers_client_id_not_empty CHECK (client_id <> ''),
    CONSTRAINT identity_providers_is_enabled_is_boolean CHECK (is_enabled IN (0, 1)),
    CONSTRAINT identity_providers_updated_not_before_created CHECK (updated_at >= created_at)
) STRICT;

CREATE UNIQUE INDEX identity_providers_issuer_client_key ON identity_providers (issuer, client_id);

CREATE TABLE external_identities (
    id          TEXT NOT NULL PRIMARY KEY,
    account_id  TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    provider_id TEXT NOT NULL REFERENCES identity_providers (id) ON DELETE CASCADE,
    -- The provider's stable user identifier (the "sub" claim), never an e-mail address.
    subject     TEXT NOT NULL,
    created_at  TEXT NOT NULL,
    CONSTRAINT external_identities_subject_not_empty CHECK (subject <> '')
) STRICT;

CREATE UNIQUE INDEX external_identities_provider_subject_key ON external_identities (provider_id, subject);
CREATE INDEX external_identities_account_id_idx ON external_identities (account_id);
