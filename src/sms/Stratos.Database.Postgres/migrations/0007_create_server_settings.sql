-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- Server-wide settings as key and JSON value (for example the default rating country, D-13).
-- Secrets do not belong here (security.md).

CREATE TABLE server_settings (
    key        text        PRIMARY KEY,
    value      jsonb       NOT NULL,
    updated_at timestamptz NOT NULL,
    CONSTRAINT server_settings_key_not_empty CHECK (key <> '')
);
