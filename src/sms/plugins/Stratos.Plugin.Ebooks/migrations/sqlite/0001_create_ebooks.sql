-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- EBK-01: the ebook data model, SQLite's version of migrations/postgres/0001_create_ebooks.sql (the reference; its
-- comments explain the model). Types as in the provider's README: uuid and timestamptz are TEXT.

CREATE TABLE plugin_ebooks_authors (
    id           TEXT NOT NULL PRIMARY KEY,
    library_id   TEXT NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name         TEXT NOT NULL,
    sort_name    TEXT NOT NULL COLLATE stratos_unicode,
    identity_key TEXT NOT NULL,
    date_added   TEXT NOT NULL,
    CONSTRAINT plugin_ebooks_authors_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_ebooks_authors_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_ebooks_authors_identity_key_known CHECK (identity_key GLOB 'name:*')
) STRICT;

CREATE UNIQUE INDEX plugin_ebooks_authors_library_identity_key ON plugin_ebooks_authors (library_id, identity_key);
CREATE INDEX plugin_ebooks_authors_library_sort_name_idx ON plugin_ebooks_authors (library_id, sort_name, id);

CREATE TABLE plugin_ebooks_series (
    id           TEXT NOT NULL PRIMARY KEY,
    library_id   TEXT NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name         TEXT NOT NULL,
    sort_name    TEXT NOT NULL COLLATE stratos_unicode,
    identity_key TEXT NOT NULL,
    date_added   TEXT NOT NULL,
    CONSTRAINT plugin_ebooks_series_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_ebooks_series_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_ebooks_series_identity_key_known CHECK (identity_key GLOB 'name:*')
) STRICT;

CREATE UNIQUE INDEX plugin_ebooks_series_library_identity_key ON plugin_ebooks_series (library_id, identity_key);
CREATE INDEX plugin_ebooks_series_library_sort_name_idx ON plugin_ebooks_series (library_id, sort_name, id);

CREATE TABLE plugin_ebooks_books (
    media_item_id  TEXT    NOT NULL PRIMARY KEY,
    library_id     TEXT    NOT NULL,
    format         TEXT    NOT NULL,
    subtitle       TEXT    NULL,
    publisher      TEXT    NULL,
    published_date TEXT    NULL,
    language       TEXT    NULL,
    isbn           TEXT    NULL,
    description    TEXT    NULL,
    page_count     INTEGER NULL,
    CONSTRAINT plugin_ebooks_books_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_ebooks_books_format_known CHECK (format IN ('epub', 'pdf')),
    CONSTRAINT plugin_ebooks_books_published_date_format
        CHECK (published_date GLOB '[0-9][0-9][0-9][0-9]'
            OR published_date GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]'
            OR published_date GLOB '[0-9][0-9][0-9][0-9]-[0-9][0-9]-[0-9][0-9]'),
    CONSTRAINT plugin_ebooks_books_isbn_format
        CHECK ((length(isbn) = 10 AND isbn GLOB '[0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9][0-9X]')
            OR (length(isbn) = 13 AND isbn NOT GLOB '*[^0-9]*')),
    CONSTRAINT plugin_ebooks_books_page_count_positive CHECK (page_count > 0)
) STRICT;

CREATE INDEX plugin_ebooks_books_isbn_idx ON plugin_ebooks_books (isbn) WHERE isbn IS NOT NULL;

CREATE TABLE plugin_ebooks_book_authors (
    book_id   TEXT    NOT NULL REFERENCES plugin_ebooks_books (media_item_id) ON DELETE CASCADE,
    author_id TEXT    NOT NULL REFERENCES plugin_ebooks_authors (id) ON DELETE CASCADE,
    position  INTEGER NOT NULL,
    CONSTRAINT plugin_ebooks_book_authors_pkey PRIMARY KEY (book_id, author_id),
    CONSTRAINT plugin_ebooks_book_authors_position_not_negative CHECK (position >= 0)
) STRICT;

CREATE INDEX plugin_ebooks_book_authors_author_idx ON plugin_ebooks_book_authors (author_id);

CREATE TABLE plugin_ebooks_book_series (
    book_id   TEXT NOT NULL REFERENCES plugin_ebooks_books (media_item_id) ON DELETE CASCADE,
    series_id TEXT NOT NULL REFERENCES plugin_ebooks_series (id) ON DELETE CASCADE,
    position  TEXT NULL,
    CONSTRAINT plugin_ebooks_book_series_pkey PRIMARY KEY (book_id, series_id),
    CONSTRAINT plugin_ebooks_book_series_position_length CHECK (length(position) BETWEEN 1 AND 20)
) STRICT;

CREATE INDEX plugin_ebooks_book_series_series_idx ON plugin_ebooks_book_series (series_id);
