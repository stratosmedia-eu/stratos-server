-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
-- Test migration for the runner tests: creates a table, then fails, so the whole script must roll back.
CREATE TABLE gizmos (id uuid PRIMARY KEY);
INSERT INTO no_such_table (id) VALUES (1);
