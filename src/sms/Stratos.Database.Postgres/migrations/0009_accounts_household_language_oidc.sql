-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUTH-02 (DECISIONS.md D-16):
--  * a stream limit of 0 means "no limit" (the default in the domain is 5);
--  * an account can be a household account (invited with the "household" box ticked);
--  * a profile has a language of its own, or follows the server's;
--  * the tables of OpenID Connect sign-in, empty until AUTH-06: one row per provider the server admin sets up,
--    and one row per person-and-provider link. A link is made only from a signed-in session.

ALTER TABLE accounts DROP CONSTRAINT accounts_max_concurrent_streams_positive;
ALTER TABLE accounts ADD CONSTRAINT accounts_max_concurrent_streams_not_negative CHECK (max_concurrent_streams >= 0);

ALTER TABLE accounts ADD COLUMN is_household boolean NOT NULL DEFAULT false;
ALTER TABLE accounts ALTER COLUMN is_household DROP DEFAULT;

ALTER TABLE profiles ADD COLUMN language text NULL;
ALTER TABLE profiles ADD CONSTRAINT profiles_language_not_empty CHECK (language <> '');

CREATE TABLE identity_providers (
    id                      uuid        PRIMARY KEY,
    -- Shown on the sign-in button.
    name                    text        NOT NULL,
    -- The OpenID Connect issuer; discovery is read from {issuer}/.well-known/openid-configuration.
    issuer                  text        NOT NULL,
    client_id               text        NOT NULL,
    -- The client secret, protected with Data Protection (security.md). Never returned by the API, never logged.
    client_secret_protected text        NULL,
    is_enabled              boolean     NOT NULL,
    created_at              timestamptz NOT NULL,
    updated_at              timestamptz NOT NULL,
    CONSTRAINT identity_providers_name_not_empty CHECK (name <> ''),
    CONSTRAINT identity_providers_issuer_not_empty CHECK (issuer <> ''),
    CONSTRAINT identity_providers_client_id_not_empty CHECK (client_id <> ''),
    CONSTRAINT identity_providers_updated_not_before_created CHECK (updated_at >= created_at)
);

CREATE UNIQUE INDEX identity_providers_issuer_client_key ON identity_providers (issuer, client_id);

CREATE TABLE external_identities (
    id          uuid        PRIMARY KEY,
    account_id  uuid        NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    provider_id uuid        NOT NULL REFERENCES identity_providers (id) ON DELETE CASCADE,
    -- The provider's stable user identifier (the "sub" claim), never an e-mail address.
    subject     text        NOT NULL,
    created_at  timestamptz NOT NULL,
    CONSTRAINT external_identities_subject_not_empty CHECK (subject <> '')
);

-- One person at one provider is one account.
CREATE UNIQUE INDEX external_identities_provider_subject_key ON external_identities (provider_id, subject);
CREATE INDEX external_identities_account_id_idx ON external_identities (account_id);
