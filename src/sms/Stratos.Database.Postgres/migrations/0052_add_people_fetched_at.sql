-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- VID-08.2c: when the person record was last fetched from the metadata source (NULL: never). A record older than six
-- months is fetched again when the person page is opened.

ALTER TABLE people ADD COLUMN fetched_at timestamptz NULL;
