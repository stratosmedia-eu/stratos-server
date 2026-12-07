-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- PQ-04 (D-39), the same change as the PostgreSQL provider's 0033: an audit checkpoint names the algorithm and the key
-- that signed it (alg: 'EdDSA'; kid: the key ID of the server key ring, 16 hexadecimal digits), so checkpoints stay
-- verifiable across a key change. Nothing writes checkpoints before AUD-02, so the table is rebuilt with the columns
-- NOT NULL (SQLite cannot add a NOT NULL column without a default); the guard stops the migration if it holds rows.

CREATE TEMP TABLE migration_guard (audit_checkpoints_were_empty INTEGER NOT NULL CHECK (audit_checkpoints_were_empty = 1));
INSERT INTO migration_guard SELECT CASE WHEN EXISTS (SELECT 1 FROM audit_checkpoints) THEN 0 ELSE 1 END;
DROP TABLE migration_guard;

DROP TABLE audit_checkpoints;

CREATE TABLE audit_checkpoints (
    id             TEXT    NOT NULL PRIMARY KEY,
    seq            INTEGER NOT NULL,
    head_hash      BLOB    NOT NULL,
    occurred_at_ms INTEGER NOT NULL,
    server_id      TEXT    NOT NULL,
    schema_version INTEGER NOT NULL,
    alg            TEXT    NOT NULL,
    kid            TEXT    NOT NULL,
    signature      BLOB    NOT NULL,
    CONSTRAINT audit_checkpoints_seq_key UNIQUE (seq),
    CONSTRAINT audit_checkpoints_hash_length CHECK (length(head_hash) = 32),
    CONSTRAINT audit_checkpoints_alg_length CHECK (length(alg) BETWEEN 1 AND 50),
    CONSTRAINT audit_checkpoints_kid_length CHECK (length(kid) BETWEEN 1 AND 64)
) STRICT;
