-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUD-02 (D-33, owner's redaction rules R2 and R4 of 2026-10-21), the same change as the SQLite provider's 0037:
--  * source_ip_full: the full source address of a failed sign-in, outside the hash. source_ip keeps the truncated address,
--    which is part of the hash from the start; the retention job clears source_ip_full after its 30 days and no longer
--    rewrites source_ip or sets redacted. Before AUD-02 nothing wrote failed sign-ins (the hooks are AUD-03), so no row
--    holds a full address in source_ip.
--  * audit_checkpoints.redacted_count: how many entries up to the checkpoint's seq were redacted when it was signed; a
--    higher count later is an alarm (R4). Default 0 as in SQLite; nothing wrote checkpoints before AUD-02.
--  * audit_checkpoints is append-only: no UPDATE or DELETE, not even for the retention job.
--  * audit_anchors: only the retention job adds one (audit_maintenance.active, as for audit_entries in 0034), and none is
--    ever changed or deleted. An anchor is what lets a gap in the chain verify, so an application bug must not write one.

ALTER TABLE audit_entries ADD COLUMN source_ip_full text NULL;

ALTER TABLE audit_checkpoints ADD COLUMN redacted_count integer NOT NULL DEFAULT 0
    CONSTRAINT audit_checkpoints_redacted_count_positive CHECK (redacted_count >= 0);

CREATE FUNCTION audit_checkpoints_protect() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
    RAISE EXCEPTION 'audit_checkpoints is append-only: % is not allowed', TG_OP
        USING ERRCODE = 'insufficient_privilege';
END $$;

CREATE TRIGGER audit_checkpoints_protect BEFORE UPDATE OR DELETE ON audit_checkpoints
    FOR EACH ROW EXECUTE FUNCTION audit_checkpoints_protect();

CREATE FUNCTION audit_anchors_protect() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
    IF TG_OP <> 'INSERT' OR (SELECT active FROM audit_maintenance WHERE id = 1) IS NOT TRUE THEN
        RAISE EXCEPTION 'audit_anchors is append-only: % is not allowed here', TG_OP
            USING ERRCODE = 'insufficient_privilege';
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER audit_anchors_protect BEFORE INSERT OR UPDATE OR DELETE ON audit_anchors
    FOR EACH ROW EXECUTE FUNCTION audit_anchors_protect();
