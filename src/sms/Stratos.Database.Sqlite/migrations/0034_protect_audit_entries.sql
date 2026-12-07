-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUD-01b (D-33, owner 2026-10-21), the same protection as the PostgreSQL provider's 0034: audit_entries is append-only.
-- A row may be changed or deleted only by the retention job (purge, later pseudonymise), which sets
-- audit_maintenance.active to 1 inside its transaction and back to 0 before it commits (a rollback restores 0 too).
-- SQLite has one writer at a time, so no other write sees the flag on. This stops a wrong query of the application; it
-- does not stop someone who can write the database file.

CREATE TABLE audit_maintenance (
    id     INTEGER NOT NULL PRIMARY KEY,
    active INTEGER NOT NULL,
    CONSTRAINT audit_maintenance_one_row CHECK (id = 1),
    CONSTRAINT audit_maintenance_active_is_boolean CHECK (active IN (0, 1))
) STRICT;

INSERT INTO audit_maintenance (id, active) VALUES (1, 0);

CREATE TRIGGER audit_entries_protect_update BEFORE UPDATE ON audit_entries WHEN (SELECT active FROM audit_maintenance WHERE id = 1) IS NOT 1 BEGIN
    SELECT RAISE(ABORT, 'audit_entries is append-only: UPDATE is allowed only for the retention job');
END;

CREATE TRIGGER audit_entries_protect_delete BEFORE DELETE ON audit_entries WHEN (SELECT active FROM audit_maintenance WHERE id = 1) IS NOT 1 BEGIN
    SELECT RAISE(ABORT, 'audit_entries is append-only: DELETE is allowed only for the retention job');
END;
