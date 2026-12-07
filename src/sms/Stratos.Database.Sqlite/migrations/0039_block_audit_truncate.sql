-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUD-02c.2, the same number as the PostgreSQL provider's 0039, which blocks TRUNCATE on the audit tables. SQLite has no
-- TRUNCATE: "DELETE FROM" without a WHERE runs the row triggers of 0034 and 0037, which already refuse it. Nothing to change;
-- the statement below only keeps the numbers of both providers the same.

SELECT 1;
