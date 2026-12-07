-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- TRK-05: persisted schedule, concurrency limit, FFmpeg priority, and temporary overrides for background analysis jobs.
-- Single-row table (id = 1). windows_json stores the normalized local-time windows as a JSON array.

CREATE TABLE job_schedule (
    id                           integer     NOT NULL,
    windows_json                 jsonb       NOT NULL,
    max_concurrent_analysis_jobs integer     NOT NULL,
    low_priority_ffmpeg          boolean     NOT NULL,
    override_kind                text        NOT NULL,
    override_until               timestamptz NULL,
    updated_at                   timestamptz NOT NULL,
    CONSTRAINT job_schedule_pkey PRIMARY KEY (id),
    CONSTRAINT job_schedule_singleton CHECK (id = 1),
    CONSTRAINT job_schedule_concurrency_range CHECK (max_concurrent_analysis_jobs BETWEEN 1 AND 16),
    CONSTRAINT job_schedule_override_known CHECK (override_kind IN ('none', 'run_now', 'pause')),
    CONSTRAINT job_schedule_pause_needs_until CHECK (override_kind <> 'pause' OR override_until IS NOT NULL)
);
