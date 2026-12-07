-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUD-02 (D-33, owner's redaction rules R2 and R4 of 2026-10-21), the same change as the PostgreSQL provider's 0037:
--  * source_ip_full: the full source address of a failed sign-in, outside the hash. source_ip keeps the truncated address,
--    which is part of the hash from the start; the retention job clears source_ip_full after its 30 days and no longer
--    rewrites source_ip or sets redacted. Before AUD-02 nothing wrote failed sign-ins (the hooks are AUD-03), so no row
--    holds a full address in source_ip.
--  * audit_checkpoints.redacted_count: how many entries up to the checkpoint's seq were redacted when it was signed; a
--    higher count later is an alarm (R4). Nothing wrote checkpoints before AUD-02; the guard stops the migration otherwise.
--  * audit_checkpoints is append-only: no UPDATE or DELETE, not even for the retention job.
--  * audit_anchors: only the retention job adds one (audit_maintenance.active, as for audit_entries in 0034), and none is
--    ever changed or deleted. An anchor is what lets a gap in the chain verify, so an application bug must not write one.

ALTER TABLE audit_entries ADD COLUMN source_ip_full TEXT NULL;

CREATE TEMP TABLE migration_guard (audit_checkpoints_were_empty INTEGER NOT NULL CHECK (audit_checkpoints_were_empty = 1));
INSERT INTO migration_guard SELECT CASE WHEN EXISTS (SELECT 1 FROM audit_checkpoints) THEN 0 ELSE 1 END;
DROP TABLE migration_guard;

ALTER TABLE audit_checkpoints ADD COLUMN redacted_count INTEGER NOT NULL DEFAULT 0 CHECK (redacted_count >= 0);

CREATE TRIGGER audit_checkpoints_protect_update BEFORE UPDATE ON audit_checkpoints BEGIN
    SELECT RAISE(ABORT, 'audit_checkpoints is append-only');
END;

CREATE TRIGGER audit_checkpoints_protect_delete BEFORE DELETE ON audit_checkpoints BEGIN
    SELECT RAISE(ABORT, 'audit_checkpoints is append-only');
END;

CREATE TRIGGER audit_anchors_protect_insert BEFORE INSERT ON audit_anchors WHEN (SELECT active FROM audit_maintenance WHERE id = 1) IS NOT 1 BEGIN
    SELECT RAISE(ABORT, 'audit_anchors is append-only: INSERT is allowed only for the retention job');
END;

CREATE TRIGGER audit_anchors_protect_update BEFORE UPDATE ON audit_anchors BEGIN
    SELECT RAISE(ABORT, 'audit_anchors is append-only');
END;

CREATE TRIGGER audit_anchors_protect_delete BEFORE DELETE ON audit_anchors BEGIN
    SELECT RAISE(ABORT, 'audit_anchors is append-only');
END;
