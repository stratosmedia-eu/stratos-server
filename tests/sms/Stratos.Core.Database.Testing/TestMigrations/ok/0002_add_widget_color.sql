-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
-- Test migration for the runner tests: a plugin-style second script.
ALTER TABLE widgets ADD COLUMN color text;
