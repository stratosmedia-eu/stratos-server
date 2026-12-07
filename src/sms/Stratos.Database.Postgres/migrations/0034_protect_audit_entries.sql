-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUD-01b (D-33, owner 2026-10-21), the same protection as the SQLite provider's 0034: audit_entries is append-only.
-- A row may be changed or deleted only by the retention job (purge, later pseudonymise), which sets
-- audit_maintenance.active to true inside its transaction and back to false before it commits (a rollback restores it
-- too). Other transactions never see the uncommitted true. This stops a wrong query of the application; it does not stop
-- the table's owner, which the separate PostgreSQL roles (before M3) will.

CREATE TABLE audit_maintenance (
    id     integer NOT NULL PRIMARY KEY,
    active boolean NOT NULL,
    CONSTRAINT audit_maintenance_one_row CHECK (id = 1)
);

INSERT INTO audit_maintenance (id, active) VALUES (1, false);

CREATE FUNCTION audit_entries_protect() RETURNS trigger LANGUAGE plpgsql AS $$ BEGIN
    IF (SELECT active FROM audit_maintenance WHERE id = 1) IS NOT TRUE THEN
        RAISE EXCEPTION 'audit_entries is append-only: % is allowed only for the retention job', TG_OP
            USING ERRCODE = 'insufficient_privilege';
    END IF;
    IF TG_OP = 'DELETE' THEN
        RETURN OLD;
    END IF;
    RETURN NEW;
END $$;

CREATE TRIGGER audit_entries_protect BEFORE UPDATE OR DELETE ON audit_entries
    FOR EACH ROW EXECUTE FUNCTION audit_entries_protect();
