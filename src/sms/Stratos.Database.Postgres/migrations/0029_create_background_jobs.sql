-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- TRK-01 (GLOSSARY: background job): the persistent background job queue. Plugins enqueue work (trickplay, intro
-- detection, loudness); the server's runner takes jobs by priority, then age, and keeps them across restarts.
--  * kind names the handler (a plugin's, so there is no list); item_id is the item the job is about, if any, and deleting
--    the item deletes its jobs.
--  * One queued or running job per kind and item (background_jobs_pending_key): enqueueing the same work again finds it.
--  * attempts counts started attempts; a job paused for a transcode or stopped with the server goes back to 'queued'
--    without counting one. not_before holds a retry back. Finished jobs (succeeded, failed) are deleted after a while.

CREATE TABLE background_jobs (
    id           uuid        PRIMARY KEY,
    kind         text        NOT NULL,
    item_id      uuid        NULL REFERENCES media_items (id) ON DELETE CASCADE,
    priority     text        NOT NULL,
    state        text        NOT NULL,
    payload      text        NULL,
    attempts     integer     NOT NULL,
    max_attempts integer     NOT NULL,
    error        text        NULL,
    created_at   timestamptz NOT NULL,
    not_before   timestamptz NOT NULL,
    started_at   timestamptz NULL,
    finished_at  timestamptz NULL,
    CONSTRAINT background_jobs_kind_length CHECK (char_length(kind) BETWEEN 1 AND 100),
    CONSTRAINT background_jobs_priority_known CHECK (priority IN ('low', 'normal', 'high')),
    CONSTRAINT background_jobs_state_known CHECK (state IN ('queued', 'running', 'succeeded', 'failed')),
    CONSTRAINT background_jobs_payload_length CHECK (char_length(payload) <= 4000),
    CONSTRAINT background_jobs_error_length CHECK (char_length(error) <= 2000),
    CONSTRAINT background_jobs_attempts_in_range CHECK (attempts >= 0 AND max_attempts >= 1),
    CONSTRAINT background_jobs_started_when_running CHECK (state <> 'running' OR started_at IS NOT NULL),
    CONSTRAINT background_jobs_finished_when_done CHECK ((state IN ('succeeded', 'failed')) = (finished_at IS NOT NULL))
);

CREATE UNIQUE INDEX background_jobs_pending_key ON background_jobs (kind, item_id) WHERE state IN ('queued', 'running');

CREATE INDEX background_jobs_queued_idx ON background_jobs (not_before) WHERE state = 'queued';

CREATE INDEX background_jobs_item_idx ON background_jobs (item_id);

CREATE INDEX background_jobs_finished_idx ON background_jobs (finished_at) WHERE finished_at IS NOT NULL;
