-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- ABK-01: the audiobook data model.
--  * A book is an item (media_items, kind 'audiobook'). A single M4B is the item's own file; a folder of MP3 files is
--    the item's own file plus one media_item_parts row per further file (the scan joins them, VID-06.3). This table
--    holds what only an audiobook has.
--  * People (authors and narrators) and book series are rows of this plugin, one per library (a library is the
--    visibility boundary, D-13), not items: they have no file, and are linked to books through the tables below.
--  * The timeline: plugin_audiobooks_files puts the book's files in playing order with their durations, so a position
--    is one number of milliseconds on the whole book; chapters are spans of that timeline and may cross a file boundary.

CREATE TABLE plugin_audiobooks_people (
    id           uuid        PRIMARY KEY,
    library_id   uuid        NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name         text        NOT NULL,
    sort_name    text        NOT NULL,
    -- 'name:' and the name in lower case with its white space folded (BookText.IdentityKey).
    identity_key text        NOT NULL,
    date_added   timestamptz NOT NULL,
    CONSTRAINT plugin_audiobooks_people_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_audiobooks_people_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_audiobooks_people_identity_key_known CHECK (identity_key LIKE 'name:%')
);

CREATE UNIQUE INDEX plugin_audiobooks_people_library_identity_key ON plugin_audiobooks_people (library_id, identity_key);
CREATE INDEX plugin_audiobooks_people_library_sort_name_idx ON plugin_audiobooks_people (library_id, sort_name, id);

CREATE TABLE plugin_audiobooks_series (
    id           uuid        PRIMARY KEY,
    library_id   uuid        NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name         text        NOT NULL,
    sort_name    text        NOT NULL,
    identity_key text        NOT NULL,
    date_added   timestamptz NOT NULL,
    CONSTRAINT plugin_audiobooks_series_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_audiobooks_series_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_audiobooks_series_identity_key_known CHECK (identity_key LIKE 'name:%')
);

CREATE UNIQUE INDEX plugin_audiobooks_series_library_identity_key ON plugin_audiobooks_series (library_id, identity_key);
CREATE INDEX plugin_audiobooks_series_library_sort_name_idx ON plugin_audiobooks_series (library_id, sort_name, id);

CREATE TABLE plugin_audiobooks_books (
    media_item_id  uuid    PRIMARY KEY,
    library_id     uuid    NOT NULL,
    subtitle       text    NULL,
    publisher      text    NULL,
    -- As precise as known: 'YYYY', 'YYYY-MM', or 'YYYY-MM-DD'.
    published_date text    NULL,
    -- BCP 47 ('en', 'hr').
    language       text    NULL,
    is_abridged    boolean NULL,
    CONSTRAINT plugin_audiobooks_books_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_audiobooks_books_subtitle_not_empty CHECK (subtitle <> ''),
    CONSTRAINT plugin_audiobooks_books_publisher_not_empty CHECK (publisher <> ''),
    CONSTRAINT plugin_audiobooks_books_published_date_format
        CHECK (published_date ~ '^[0-9]{4}(-[0-9]{2}(-[0-9]{2})?)?$'),
    CONSTRAINT plugin_audiobooks_books_language_not_empty CHECK (language <> '')
);

CREATE TABLE plugin_audiobooks_book_people (
    book_id   uuid    NOT NULL REFERENCES plugin_audiobooks_books (media_item_id) ON DELETE CASCADE,
    person_id uuid    NOT NULL REFERENCES plugin_audiobooks_people (id) ON DELETE CASCADE,
    role      text    NOT NULL,
    -- Credit order within the role, from 0.
    position  integer NOT NULL,
    CONSTRAINT plugin_audiobooks_book_people_pkey PRIMARY KEY (book_id, role, person_id),
    CONSTRAINT plugin_audiobooks_book_people_role_known CHECK (role IN ('author', 'narrator')),
    CONSTRAINT plugin_audiobooks_book_people_position_not_negative CHECK (position >= 0)
);

CREATE INDEX plugin_audiobooks_book_people_person_idx ON plugin_audiobooks_book_people (person_id, role);

CREATE TABLE plugin_audiobooks_book_series (
    book_id   uuid NOT NULL REFERENCES plugin_audiobooks_books (media_item_id) ON DELETE CASCADE,
    series_id uuid NOT NULL REFERENCES plugin_audiobooks_series (id) ON DELETE CASCADE,
    -- As the publisher writes it ('1', '2.5', '0'); NULL when the book has no number in the series.
    position  text NULL,
    CONSTRAINT plugin_audiobooks_book_series_pkey PRIMARY KEY (book_id, series_id),
    CONSTRAINT plugin_audiobooks_book_series_position_length CHECK (length(position) BETWEEN 1 AND 20)
);

CREATE INDEX plugin_audiobooks_book_series_series_idx ON plugin_audiobooks_book_series (series_id);

CREATE TABLE plugin_audiobooks_files (
    book_id     uuid    NOT NULL REFERENCES plugin_audiobooks_books (media_item_id) ON DELETE CASCADE,
    -- Playing order, from 0.
    position    integer NOT NULL,
    -- The further file of the item this is; NULL for the item's own file (media_items.path).
    part_id     uuid    NULL REFERENCES media_item_parts (id) ON DELETE CASCADE,
    -- 0 until the file was read.
    duration_ms bigint  NOT NULL,
    CONSTRAINT plugin_audiobooks_files_pkey PRIMARY KEY (book_id, position),
    CONSTRAINT plugin_audiobooks_files_position_not_negative CHECK (position >= 0),
    CONSTRAINT plugin_audiobooks_files_duration_not_negative CHECK (duration_ms >= 0)
);

CREATE UNIQUE INDEX plugin_audiobooks_files_part_key ON plugin_audiobooks_files (part_id) WHERE part_id IS NOT NULL;
CREATE UNIQUE INDEX plugin_audiobooks_files_own_file_key ON plugin_audiobooks_files (book_id) WHERE part_id IS NULL;

CREATE TABLE plugin_audiobooks_chapters (
    book_id  uuid    NOT NULL REFERENCES plugin_audiobooks_books (media_item_id) ON DELETE CASCADE,
    position integer NOT NULL,
    title    text    NOT NULL,
    -- On the book's timeline, not within one file.
    start_ms bigint  NOT NULL,
    end_ms   bigint  NOT NULL,
    CONSTRAINT plugin_audiobooks_chapters_pkey PRIMARY KEY (book_id, position),
    CONSTRAINT plugin_audiobooks_chapters_position_not_negative CHECK (position >= 0),
    CONSTRAINT plugin_audiobooks_chapters_title_not_empty CHECK (title <> ''),
    CONSTRAINT plugin_audiobooks_chapters_span CHECK (start_ms >= 0 AND end_ms > start_ms)
);
