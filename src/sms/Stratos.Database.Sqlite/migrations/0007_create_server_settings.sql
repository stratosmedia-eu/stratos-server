-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- Server-wide settings as key and JSON value (for example the default rating country, D-13).
-- Secrets do not belong here (security.md).

CREATE TABLE server_settings (
    key        TEXT NOT NULL PRIMARY KEY,
    value      TEXT NOT NULL,
    updated_at TEXT NOT NULL,
    CONSTRAINT server_settings_key_not_empty CHECK (key <> ''),
    CONSTRAINT server_settings_value_is_json CHECK (json_valid(value))
) STRICT;
