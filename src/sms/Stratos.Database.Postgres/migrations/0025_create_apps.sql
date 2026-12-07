-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- APPS-01 (DECISIONS.md D-05, ROADMAP APPS): the stores of Orbit and the apps installed from them.
--  * package_stores: the official store (one row, created here, no URL: its address and key are pinned in the server)
--    and the third-party stores an admin adds later (ORB-03). No third-party store is ever created by a migration.
--  * installed_apps: one row per installed app, with the store it came from. An app is updated only from that store; an
--    app with the same identifier in another store is a different app, refused while this one is installed.
--  * installed_app_accounts: the accounts that may use an app that is not open to every account (all_accounts).
-- Nothing here runs an app; the Apps section only lists them.

CREATE TABLE package_stores (
    id          uuid        NOT NULL PRIMARY KEY,
    name        text        NOT NULL,
    url         text        NULL,
    is_official boolean     NOT NULL,
    added_at    timestamptz NOT NULL,
    CONSTRAINT package_stores_name_length CHECK (char_length(name) BETWEEN 1 AND 100),
    CONSTRAINT package_stores_url_exactly_third_party CHECK (is_official = (url IS NULL)),
    CONSTRAINT package_stores_url_key UNIQUE (url)
);

CREATE UNIQUE INDEX package_stores_one_official ON package_stores (is_official) WHERE is_official;

INSERT INTO package_stores (id, name, url, is_official, added_at)
VALUES ('01990000-0000-7000-8000-000000000001', 'Orbit', NULL, true, '2026-10-17T00:00:00Z');

CREATE TABLE installed_apps (
    id           uuid        NOT NULL PRIMARY KEY,
    store_id     uuid        NOT NULL REFERENCES package_stores (id) ON DELETE RESTRICT,
    app_id       text        NOT NULL,
    name         text        NOT NULL,
    version      text        NOT NULL,
    tier         text        NOT NULL,
    clients      text        NOT NULL,
    all_accounts boolean     NOT NULL,
    installed_at timestamptz NOT NULL,
    updated_at   timestamptz NOT NULL,
    CONSTRAINT installed_apps_app_id_key UNIQUE (app_id),
    CONSTRAINT installed_apps_app_id_format CHECK (app_id ~ '^[a-z][a-z0-9_]{0,39}$'),
    CONSTRAINT installed_apps_name_length CHECK (char_length(name) BETWEEN 1 AND 100),
    CONSTRAINT installed_apps_version_length CHECK (char_length(version) BETWEEN 1 AND 64),
    CONSTRAINT installed_apps_tier_known CHECK (tier IN ('micro', 'mini', 'full')),
    CONSTRAINT installed_apps_clients_known CHECK (clients ~ '^(smp|ssm|smpTvWeb)(,(smp|ssm|smpTvWeb))*$')
);

CREATE INDEX installed_apps_store_id_idx ON installed_apps (store_id);

CREATE TABLE installed_app_accounts (
    installed_app_id uuid NOT NULL REFERENCES installed_apps (id) ON DELETE CASCADE,
    account_id       uuid NOT NULL REFERENCES accounts (id) ON DELETE CASCADE,
    CONSTRAINT installed_app_accounts_pkey PRIMARY KEY (installed_app_id, account_id)
);

CREATE INDEX installed_app_accounts_account_id_idx ON installed_app_accounts (account_id);
