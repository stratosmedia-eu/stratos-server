-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- CMX-01: the comics data model, SQLite's version of migrations/postgres/0001_create_comics.sql (the reference; its
-- comments explain the model). Types as in the provider's README: uuid is TEXT, boolean is INTEGER.

CREATE TABLE plugin_comics_issues (
    media_item_id     TEXT    NOT NULL PRIMARY KEY,
    library_id        TEXT    NOT NULL,
    format            TEXT    NOT NULL,
    series_name       TEXT    NULL,
    number            TEXT    NULL,
    volume            INTEGER NULL,
    summary           TEXT    NULL,
    publisher         TEXT    NULL,
    published_date    TEXT    NULL,
    language          TEXT    NULL,
    is_manga          INTEGER NOT NULL,
    reading_direction TEXT    NOT NULL,
    age_rating        TEXT    NULL,
    CONSTRAINT plugin_comics_issues_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_comics_issues_format_known CHECK (format IN ('cbz', 'cbr', 'cb7', 'cbt', 'pdf')),
    CONSTRAINT plugin_comics_issues_number_length CHECK (length(number) BETWEEN 1 AND 20),
    CONSTRAINT plugin_comics_issues_volume_not_negative CHECK (volume >= 0),
    CONSTRAINT plugin_comics_issues_published_date_format
        CHECK (published_date GLOB '[0-9][0-9][0-9][0-9]'
            OR published_date GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]'
            OR published_date GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'),
    CONSTRAINT plugin_comics_issues_is_manga_is_boolean CHECK (is_manga IN (0, 1)),
    CONSTRAINT plugin_comics_issues_reading_direction_known CHECK (reading_direction IN ('ltr', 'rtl'))
) STRICT;

CREATE TABLE plugin_comics_credits (
    issue_id TEXT    NOT NULL REFERENCES plugin_comics_issues (media_item_id) ON DELETE CASCADE,
    position INTEGER NOT NULL,
    role     TEXT    NOT NULL,
    name     TEXT    NOT NULL,
    CONSTRAINT plugin_comics_credits_pkey PRIMARY KEY (issue_id, position),
    CONSTRAINT plugin_comics_credits_role_known
        CHECK (role IN ('writer', 'penciller', 'inker', 'colorist', 'letterer', 'coverArtist', 'editor', 'translator')),
    CONSTRAINT plugin_comics_credits_name_not_empty CHECK (name <> '')
) STRICT;

CREATE TABLE plugin_comics_pages (
    issue_id       TEXT    NOT NULL REFERENCES plugin_comics_issues (media_item_id) ON DELETE CASCADE,
    position       INTEGER NOT NULL,
    entry_name     TEXT    NOT NULL,
    size_bytes     INTEGER NOT NULL,
    page_type      TEXT    NOT NULL,
    is_double_page INTEGER NOT NULL,
    width          INTEGER NULL,
    height         INTEGER NULL,
    CONSTRAINT plugin_comics_pages_pkey PRIMARY KEY (issue_id, position),
    CONSTRAINT plugin_comics_pages_position_not_negative CHECK (position >= 0),
    CONSTRAINT plugin_comics_pages_entry_name_not_empty CHECK (entry_name <> ''),
    CONSTRAINT plugin_comics_pages_size_not_negative CHECK (size_bytes >= 0),
    CONSTRAINT plugin_comics_pages_page_type_known CHECK (page_type IN
        ('story', 'frontCover', 'innerCover', 'roundup', 'advertisement', 'editorial', 'letters', 'preview', 'backCover', 'other', 'deleted')),
    CONSTRAINT plugin_comics_pages_is_double_page_is_boolean CHECK (is_double_page IN (0, 1)),
    CONSTRAINT plugin_comics_pages_size_positive CHECK (width > 0 AND height > 0)
) STRICT;
