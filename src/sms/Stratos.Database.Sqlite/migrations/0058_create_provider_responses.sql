-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- GAPS #10 (VID-02.8, D-08): answers of an outside metadata provider (TMDb), kept so that a restart does not fetch
-- everything again. One row per request. fetched_at is when the provider answered; next_refresh_at is the staggered date
-- after which the row is fetched again (never more than six months after fetched_at, the limit of TMDb terms). body is the
-- answer as the provider sent it; NULL means the provider answered "not found".

CREATE TABLE provider_responses (
    provider        TEXT NOT NULL,
    request_key     TEXT NOT NULL,
    body            TEXT NULL,
    fetched_at      TEXT NOT NULL,
    next_refresh_at TEXT NOT NULL,
    CONSTRAINT provider_responses_pkey PRIMARY KEY (provider, request_key),
    CONSTRAINT provider_responses_body_json CHECK (body IS NULL OR json_valid(body))
) STRICT;

-- Finding what is due and removing what is older than the provider's limit.
CREATE INDEX provider_responses_fetched_at_idx ON provider_responses (provider, fetched_at);
