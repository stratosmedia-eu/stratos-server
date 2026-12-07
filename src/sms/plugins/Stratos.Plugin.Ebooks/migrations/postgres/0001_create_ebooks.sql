-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- EBK-01: the ebook data model.
--  * A book is an item (media_items, kind 'book'), one EPUB or PDF file. This plugin's tables hold what only books have.
--  * Authors and book series are rows of this plugin, one per library (a library is the visibility boundary, D-13), not
--    items, linked to books below. A series position is text ('1', '2.5').

CREATE TABLE plugin_ebooks_authors (
    id           uuid        PRIMARY KEY,
    library_id   uuid        NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name         text        NOT NULL,
    sort_name    text        NOT NULL,
    identity_key text        NOT NULL,
    date_added   timestamptz NOT NULL,
    CONSTRAINT plugin_ebooks_authors_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_ebooks_authors_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_ebooks_authors_identity_key_known CHECK (identity_key LIKE 'name:%')
);

CREATE UNIQUE INDEX plugin_ebooks_authors_library_identity_key ON plugin_ebooks_authors (library_id, identity_key);
CREATE INDEX plugin_ebooks_authors_library_sort_name_idx ON plugin_ebooks_authors (library_id, sort_name, id);

CREATE TABLE plugin_ebooks_series (
    id           uuid        PRIMARY KEY,
    library_id   uuid        NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name         text        NOT NULL,
    sort_name    text        NOT NULL,
    identity_key text        NOT NULL,
    date_added   timestamptz NOT NULL,
    CONSTRAINT plugin_ebooks_series_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_ebooks_series_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_ebooks_series_identity_key_known CHECK (identity_key LIKE 'name:%')
);

CREATE UNIQUE INDEX plugin_ebooks_series_library_identity_key ON plugin_ebooks_series (library_id, identity_key);
CREATE INDEX plugin_ebooks_series_library_sort_name_idx ON plugin_ebooks_series (library_id, sort_name, id);

CREATE TABLE plugin_ebooks_books (
    media_item_id  uuid    PRIMARY KEY,
    library_id     uuid    NOT NULL,
    format         text    NOT NULL,
    subtitle       text    NULL,
    publisher      text    NULL,
    -- As precise as known: 'YYYY', 'YYYY-MM', or 'YYYY-MM-DD'.
    published_date text    NULL,
    language       text    NULL,
    -- ISBN-10 or ISBN-13, digits only (an ISBN-10 may end in X), check digit verified.
    isbn           text    NULL,
    description    text    NULL,
    page_count     integer NULL,
    CONSTRAINT plugin_ebooks_books_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_ebooks_books_format_known CHECK (format IN ('epub', 'pdf')),
    CONSTRAINT plugin_ebooks_books_published_date_format CHECK (published_date ~ '^[0-9]{4}(-[0-9]{2}(-[0-9]{2})?)?$'),
    CONSTRAINT plugin_ebooks_books_isbn_format CHECK (isbn ~ '^([0-9]{9}[0-9X]|[0-9]{13})$'),
    CONSTRAINT plugin_ebooks_books_page_count_positive CHECK (page_count > 0)
);

CREATE INDEX plugin_ebooks_books_isbn_idx ON plugin_ebooks_books (isbn) WHERE isbn IS NOT NULL;

CREATE TABLE plugin_ebooks_book_authors (
    book_id   uuid    NOT NULL REFERENCES plugin_ebooks_books (media_item_id) ON DELETE CASCADE,
    author_id uuid    NOT NULL REFERENCES plugin_ebooks_authors (id) ON DELETE CASCADE,
    position  integer NOT NULL,
    CONSTRAINT plugin_ebooks_book_authors_pkey PRIMARY KEY (book_id, author_id),
    CONSTRAINT plugin_ebooks_book_authors_position_not_negative CHECK (position >= 0)
);

CREATE INDEX plugin_ebooks_book_authors_author_idx ON plugin_ebooks_book_authors (author_id);

CREATE TABLE plugin_ebooks_book_series (
    book_id   uuid NOT NULL REFERENCES plugin_ebooks_books (media_item_id) ON DELETE CASCADE,
    series_id uuid NOT NULL REFERENCES plugin_ebooks_series (id) ON DELETE CASCADE,
    position  text NULL,
    CONSTRAINT plugin_ebooks_book_series_pkey PRIMARY KEY (book_id, series_id),
    CONSTRAINT plugin_ebooks_book_series_position_length CHECK (length(position) BETWEEN 1 AND 20)
);

CREATE INDEX plugin_ebooks_book_series_series_idx ON plugin_ebooks_book_series (series_id);
