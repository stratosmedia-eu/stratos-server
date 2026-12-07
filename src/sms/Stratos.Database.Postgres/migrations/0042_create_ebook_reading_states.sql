-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- EBK-02: each profile's position is owned by the Ebooks plugin: an EPUB stores its CFI and a percentage, a PDF a percentage.
-- Percentage 100 means finished. PlaybackState stays millisecond-based.

CREATE TABLE plugin_ebooks_reading_states (
    profile_id UUID NOT NULL REFERENCES profiles(id) ON DELETE CASCADE,
    book_id UUID NOT NULL REFERENCES media_items(id) ON DELETE CASCADE,
    cfi TEXT,
    percentage NUMERIC(5, 2),
    updated_at TIMESTAMPTZ NOT NULL,
    PRIMARY KEY (profile_id, book_id),
    CHECK (
        percentage IS NOT NULL AND percentage BETWEEN 0 AND 100
        AND (cfi IS NULL OR length(cfi) BETWEEN 1 AND 4096)
    )
);

CREATE INDEX ix_plugin_ebooks_reading_states_continue
    ON plugin_ebooks_reading_states (profile_id, updated_at DESC, book_id)
    WHERE percentage IS NULL OR percentage < 100;
