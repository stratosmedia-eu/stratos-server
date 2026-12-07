-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- APPS-01, the same change as the PostgreSQL provider's 0025: the stores of Orbit (the official one created here, no
-- third-party store ever by a migration), the installed apps with their store of origin, and who may use them.
-- SQLite has no regular expressions: the identifier and the clients are checked with GLOB and by the server.

CREATE TABLE package_stores (
    id          TEXT    NOT NULL PRIMARY KEY,
    name        TEXT    NOT NULL,
    url         TEXT    NULL,
    is_official INTEGER NOT NULL,
    added_at    TEXT    NOT NULL,
    CONSTRAINT package_stores_is_official_is_boolean CHECK (is_official IN (0, 1)),
    CONSTRAINT package_stores_name_length CHECK (length(name) BETWEEN 1 AND 100),
    CONSTRAINT package_stores_url_exactly_third_party CHECK (is_official = (url IS NULL))
) STRICT;

CREATE UNIQUE INDEX package_stores_url_key ON package_stores (url);
CREATE UNIQUE INDEX package_stores_one_official ON package_stores (is_official) WHERE is_official = 1;

INSERT INTO package_stores (id, name, url, is_official, added_at)
VALUES ('01990000-0000-7000-8000-000000000001', 'Orbit', NULL, 1, '2026-10-17T00:00:00.000000Z');

CREATE TABLE installed_apps (
    id           TEXT    NOT NULL PRIMARY KEY,
    store_id     TEXT    NOT NULL REFERENCES package_stores (id) ON DELETE RESTRICT,
    app_id       TEXT    NOT NULL,
    name         TEXT    NOT NULL,
    version      TEXT    NOT NULL,
    tier         TEXT    NOT NULL,
    clients      TEXT    NOT NULL,
    all_accounts INTEGER NOT NULL,
    installed_at TEXT    NOT NULL,
    updated_at   TEXT    NOT NULL,
    CONSTRAINT installed_apps_all_accounts_is_boolean CHECK (all_accounts IN (0, 1)),
    CONSTRAINT installed_apps_app_id_format CHECK (length(app_id) BETWEEN 1 AND 40 AND app_id GLOB '[a-z]*' AND app_id NOT GLOB '*[^a-z0-9_]*'),
    CONSTRAINT installed_apps_name_length CHECK (length(name) BETWEEN 1 AND 100),
    CONSTRAINT installed_apps_version_length CHECK (length(version) BETWEEN 1 AND 64),
    CONSTRAINT installed_apps_tier_known CHECK (tier IN ('micro', 'mini', 'full')),
    CONSTRAINT installed_apps_clients_known CHECK (length(clients) > 0
        AND (',' || clients || ',') NOT GLOB '*,,*'
        AND replace(replace(replace(',' || clients || ',', ',smpTvWeb,', ','), ',ssm,', ','), ',smp,', ',') NOT GLOB '*[^,]*')
) STRICT;

CREATE UNIQUE INDEX installed_apps_app_id_key ON installed_apps (app_id);
CREATE INDEX installed_apps_store_id_idx ON installed_apps (store_id);

CREATE TABLE installed_app_accounts (
    installed_app_id TEXT NOT NULL REFERENCES installed_apps (id) ON DELETE CASCADE,
    account_id       TEXT NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    CONSTRAINT installed_app_accounts_pkey PRIMARY KEY (installed_app_id, account_id)
) STRICT;

CREATE INDEX installed_app_accounts_account_id_idx ON installed_app_accounts (account_id);
