-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- AUD-01 (D-33, GLOSSARY: audit trail): the append-only, hash-chained audit trail.
--  * seq is unique: one chain, appended one writer at a time. entry_hash = SHA-256(canonical fields || prev_hash); prev_hash is
--    32 zero bytes for the first entry. Times are epoch milliseconds UTC. details is a JSON object text with allowlisted keys.
--  * redacted marks an entry whose personal fields were rewritten (erasure, old failed-sign-in address); its stored hash is kept.
--  * audit_anchors: where a purge removed a run of entries, the last removed seq and its hash (the next entry's prev_hash), so
--    the chain still verifies from there.
--  * audit_checkpoints: signed notes of the chain head (written by AUD-02).

CREATE TABLE audit_entries (
    id             TEXT    NOT NULL PRIMARY KEY,
    seq            INTEGER NOT NULL,
    occurred_at_ms INTEGER NOT NULL,
    trail          TEXT    NOT NULL,
    event_type     TEXT    NOT NULL,
    result         TEXT    NOT NULL,
    reason_code    TEXT    NULL,
    actor_kind     TEXT    NOT NULL,
    actor_id       TEXT    NULL,
    profile_id     TEXT    NULL,
    subject_type   TEXT    NULL,
    subject_id     TEXT    NULL,
    source_ip      TEXT    NULL,
    client_family  TEXT    NULL,
    correlation_id TEXT    NOT NULL,
    details        TEXT    NOT NULL,
    prev_hash      BLOB    NOT NULL,
    entry_hash     BLOB    NOT NULL,
    redacted       INTEGER NOT NULL,
    schema_version INTEGER NOT NULL,
    server_version TEXT    NOT NULL,
    CONSTRAINT audit_entries_seq_key UNIQUE (seq),
    CONSTRAINT audit_entries_seq_positive CHECK (seq >= 1),
    CONSTRAINT audit_entries_trail_known CHECK (trail IN ('basic', 'extended')),
    CONSTRAINT audit_entries_result_known CHECK (result IN ('success', 'failure', 'denied')),
    CONSTRAINT audit_entries_actor_kind_known CHECK (actor_kind IN ('user', 'admin', 'system', 'cli', 'anonymous')),
    CONSTRAINT audit_entries_redacted_is_boolean CHECK (redacted IN (0, 1)),
    CONSTRAINT audit_entries_event_type_length CHECK (length(event_type) BETWEEN 1 AND 100),
    CONSTRAINT audit_entries_details_length CHECK (length(details) <= 4000),
    CONSTRAINT audit_entries_hash_length CHECK (length(prev_hash) = 32 AND length(entry_hash) = 32)
) STRICT;

CREATE INDEX audit_entries_time_idx ON audit_entries (occurred_at_ms);

CREATE INDEX audit_entries_event_type_idx ON audit_entries (event_type, occurred_at_ms);

CREATE INDEX audit_entries_actor_idx ON audit_entries (actor_id, occurred_at_ms) WHERE actor_id IS NOT NULL;

CREATE INDEX audit_entries_subject_idx ON audit_entries (subject_id, occurred_at_ms) WHERE subject_id IS NOT NULL;

CREATE TABLE audit_anchors (
    after_seq     INTEGER NOT NULL PRIMARY KEY,
    purged_hash   BLOB    NOT NULL,
    purged_count  INTEGER NOT NULL,
    created_at_ms INTEGER NOT NULL,
    CONSTRAINT audit_anchors_hash_length CHECK (length(purged_hash) = 32),
    CONSTRAINT audit_anchors_count_positive CHECK (purged_count >= 1)
) STRICT;

CREATE TABLE audit_checkpoints (
    id             TEXT    NOT NULL PRIMARY KEY,
    seq            INTEGER NOT NULL,
    head_hash      BLOB    NOT NULL,
    occurred_at_ms INTEGER NOT NULL,
    server_id      TEXT    NOT NULL,
    schema_version INTEGER NOT NULL,
    signature      BLOB    NOT NULL,
    CONSTRAINT audit_checkpoints_seq_key UNIQUE (seq),
    CONSTRAINT audit_checkpoints_hash_length CHECK (length(head_hash) = 32)
) STRICT;
