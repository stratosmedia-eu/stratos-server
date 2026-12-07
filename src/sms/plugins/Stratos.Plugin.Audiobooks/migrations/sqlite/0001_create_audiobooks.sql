-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- ABK-01: the audiobook data model, SQLite's version of migrations/postgres/0001_create_audiobooks.sql (the reference;
-- its comments explain the model). Types as in the provider's README: uuid and timestamptz are TEXT, boolean is INTEGER.

CREATE TABLE plugin_audiobooks_people (
    id           TEXT NOT NULL PRIMARY KEY,
    library_id   TEXT NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name         TEXT NOT NULL,
    sort_name    TEXT NOT NULL COLLATE stratos_unicode,
    identity_key TEXT NOT NULL,
    date_added   TEXT NOT NULL,
    CONSTRAINT plugin_audiobooks_people_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_audiobooks_people_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_audiobooks_people_identity_key_known CHECK (identity_key GLOB 'name:*')
) STRICT;

CREATE UNIQUE INDEX plugin_audiobooks_people_library_identity_key ON plugin_audiobooks_people (library_id, identity_key);
CREATE INDEX plugin_audiobooks_people_library_sort_name_idx ON plugin_audiobooks_people (library_id, sort_name, id);

CREATE TABLE plugin_audiobooks_series (
    id           TEXT NOT NULL PRIMARY KEY,
    library_id   TEXT NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name         TEXT NOT NULL,
    sort_name    TEXT NOT NULL COLLATE stratos_unicode,
    identity_key TEXT NOT NULL,
    date_added   TEXT NOT NULL,
    CONSTRAINT plugin_audiobooks_series_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_audiobooks_series_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_audiobooks_series_identity_key_known CHECK (identity_key GLOB 'name:*')
) STRICT;

CREATE UNIQUE INDEX plugin_audiobooks_series_library_identity_key ON plugin_audiobooks_series (library_id, identity_key);
CREATE INDEX plugin_audiobooks_series_library_sort_name_idx ON plugin_audiobooks_series (library_id, sort_name, id);

CREATE TABLE plugin_audiobooks_books (
    media_item_id  TEXT    NOT NULL PRIMARY KEY,
    library_id     TEXT    NOT NULL,
    subtitle       TEXT    NULL,
    publisher      TEXT    NULL,
    published_date TEXT    NULL,
    language       TEXT    NULL,
    is_abridged    INTEGER NULL,
    CONSTRAINT plugin_audiobooks_books_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_audiobooks_books_subtitle_not_empty CHECK (subtitle <> ''),
    CONSTRAINT plugin_audiobooks_books_publisher_not_empty CHECK (publisher <> ''),
    CONSTRAINT plugin_audiobooks_books_published_date_format
        CHECK (published_date GLOB '[0-9][0-9][0-9][0-9]'
            OR published_date GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]'
            OR published_date GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'),
    CONSTRAINT plugin_audiobooks_books_language_not_empty CHECK (language <> ''),
    CONSTRAINT plugin_audiobooks_books_is_abridged_is_boolean CHECK (is_abridged IN (0, 1))
) STRICT;

CREATE TABLE plugin_audiobooks_book_people (
    book_id   TEXT    NOT NULL REFERENCES plugin_audiobooks_books (media_item_id) ON DELETE CASCADE,
    person_id TEXT    NOT NULL REFERENCES plugin_audiobooks_people (id) ON DELETE CASCADE,
    role      TEXT    NOT NULL,
    position  INTEGER NOT NULL,
    CONSTRAINT plugin_audiobooks_book_people_pkey PRIMARY KEY (book_id, role, person_id),
    CONSTRAINT plugin_audiobooks_book_people_role_known CHECK (role IN ('author', 'narrator')),
    CONSTRAINT plugin_audiobooks_book_people_position_not_negative CHECK (position >= 0)
) STRICT;

CREATE INDEX plugin_audiobooks_book_people_person_idx ON plugin_audiobooks_book_people (person_id, role);

CREATE TABLE plugin_audiobooks_book_series (
    book_id   TEXT NOT NULL REFERENCES plugin_audiobooks_books (media_item_id) ON DELETE CASCADE,
    series_id TEXT NOT NULL REFERENCES plugin_audiobooks_series (id) ON DELETE CASCADE,
    position  TEXT NULL,
    CONSTRAINT plugin_audiobooks_book_series_pkey PRIMARY KEY (book_id, series_id),
    CONSTRAINT plugin_audiobooks_book_series_position_length CHECK (length(position) BETWEEN 1 AND 20)
) STRICT;

CREATE INDEX plugin_audiobooks_book_series_series_idx ON plugin_audiobooks_book_series (series_id);

CREATE TABLE plugin_audiobooks_files (
    book_id     TEXT    NOT NULL REFERENCES plugin_audiobooks_books (media_item_id) ON DELETE CASCADE,
    position    INTEGER NOT NULL,
    part_id     TEXT    NULL REFERENCES media_item_parts (id) ON DELETE CASCADE,
    duration_ms INTEGER NOT NULL,
    CONSTRAINT plugin_audiobooks_files_pkey PRIMARY KEY (book_id, position),
    CONSTRAINT plugin_audiobooks_files_position_not_negative CHECK (position >= 0),
    CONSTRAINT plugin_audiobooks_files_duration_not_negative CHECK (duration_ms >= 0)
) STRICT;

CREATE UNIQUE INDEX plugin_audiobooks_files_part_key ON plugin_audiobooks_files (part_id) WHERE part_id IS NOT NULL;
CREATE UNIQUE INDEX plugin_audiobooks_files_own_file_key ON plugin_audiobooks_files (book_id) WHERE part_id IS NULL;

CREATE TABLE plugin_audiobooks_chapters (
    book_id  TEXT    NOT NULL REFERENCES plugin_audiobooks_books (media_item_id) ON DELETE CASCADE,
    position INTEGER NOT NULL,
    title    TEXT    NOT NULL,
    start_ms INTEGER NOT NULL,
    end_ms   INTEGER NOT NULL,
    CONSTRAINT plugin_audiobooks_chapters_pkey PRIMARY KEY (book_id, position),
    CONSTRAINT plugin_audiobooks_chapters_position_not_negative CHECK (position >= 0),
    CONSTRAINT plugin_audiobooks_chapters_title_not_empty CHECK (title <> ''),
    CONSTRAINT plugin_audiobooks_chapters_span CHECK (start_ms >= 0 AND end_ms > start_ms)
) STRICT;
