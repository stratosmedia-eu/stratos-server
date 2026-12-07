-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.

ALTER TABLE plugin_comics_issues ADD COLUMN series_group text NULL;
ALTER TABLE plugin_comics_issues ADD COLUMN story_arc text NULL;
