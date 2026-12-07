-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUD-02c.2 (security review of AUD-02), the same number as the SQLite provider's 0039: the append-only triggers of
-- audit_entries (0034), audit_checkpoints and audit_anchors (0037) are row-level, and TRUNCATE fires no row trigger, so it
-- emptied the trail and its checkpoints past them. A statement-level BEFORE TRUNCATE trigger on each table refuses it,
-- also during the retention job: the purge deletes rows one run at a time and never truncates.

CREATE FUNCTION audit_truncate_protect() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
    RAISE EXCEPTION '% is append-only: TRUNCATE is not allowed', TG_TABLE_NAME
        USING ERRCODE = 'insufficient_privilege';
END $$;

CREATE TRIGGER audit_entries_no_truncate BEFORE TRUNCATE ON audit_entries
    FOR EACH STATEMENT EXECUTE FUNCTION audit_truncate_protect();

CREATE TRIGGER audit_checkpoints_no_truncate BEFORE TRUNCATE ON audit_checkpoints
    FOR EACH STATEMENT EXECUTE FUNCTION audit_truncate_protect();

CREATE TRIGGER audit_anchors_no_truncate BEFORE TRUNCATE ON audit_anchors
    FOR EACH STATEMENT EXECUTE FUNCTION audit_truncate_protect();
