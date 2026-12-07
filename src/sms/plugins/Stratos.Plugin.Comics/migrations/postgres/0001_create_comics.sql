-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- CMX-01: the comics data model.
--  * A comic file is an item (media_items, kind 'comicIssue'); a series folder is a container item ('comicSeries') above
--    it. These tables hold what only comics have: numbering, reading direction, credits, and the pages in reading order.
--  * Pages are addressed by position, never by a name on disk: entry_name is the image's name inside the archive, read
--    through the archive library only (CMX-02).

CREATE TABLE plugin_comics_issues (
    media_item_id     uuid    PRIMARY KEY,
    library_id        uuid    NOT NULL,
    format            text    NOT NULL,
    series_name       text    NULL,
    -- As written: '1', '12.5', 'Annual 1'.
    number            text    NULL,
    volume            integer NULL,
    summary           text    NULL,
    publisher         text    NULL,
    published_date    text    NULL,
    language          text    NULL,
    is_manga          boolean NOT NULL,
    reading_direction text    NOT NULL,
    -- As ComicInfo writes it ('Teen', 'M'); mapped to content ratings later (D-13).
    age_rating        text    NULL,
    CONSTRAINT plugin_comics_issues_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_comics_issues_format_known CHECK (format IN ('cbz', 'cbr', 'cb7', 'cbt', 'pdf')),
    CONSTRAINT plugin_comics_issues_number_length CHECK (length(number) BETWEEN 1 AND 20),
    CONSTRAINT plugin_comics_issues_volume_not_negative CHECK (volume >= 0),
    CONSTRAINT plugin_comics_issues_published_date_format CHECK (published_date ~ '^[0-9]{4}(-[0-9]{2}(-[0-9]{2})?)?$'),
    CONSTRAINT plugin_comics_issues_reading_direction_known CHECK (reading_direction IN ('ltr', 'rtl'))
);

CREATE TABLE plugin_comics_credits (
    issue_id uuid    NOT NULL REFERENCES plugin_comics_issues (media_item_id) ON DELETE CASCADE,
    position integer NOT NULL,
    role     text    NOT NULL,
    name     text    NOT NULL,
    CONSTRAINT plugin_comics_credits_pkey PRIMARY KEY (issue_id, position),
    CONSTRAINT plugin_comics_credits_role_known
        CHECK (role IN ('writer', 'penciller', 'inker', 'colorist', 'letterer', 'coverArtist', 'editor', 'translator')),
    CONSTRAINT plugin_comics_credits_name_not_empty CHECK (name <> '')
);

CREATE TABLE plugin_comics_pages (
    issue_id       uuid    NOT NULL REFERENCES plugin_comics_issues (media_item_id) ON DELETE CASCADE,
    -- Reading order, from 0.
    position       integer NOT NULL,
    entry_name     text    NOT NULL,
    size_bytes     bigint  NOT NULL,
    page_type      text    NOT NULL,
    is_double_page boolean NOT NULL,
    width          integer NULL,
    height         integer NULL,
    CONSTRAINT plugin_comics_pages_pkey PRIMARY KEY (issue_id, position),
    CONSTRAINT plugin_comics_pages_position_not_negative CHECK (position >= 0),
    CONSTRAINT plugin_comics_pages_entry_name_not_empty CHECK (entry_name <> ''),
    CONSTRAINT plugin_comics_pages_size_not_negative CHECK (size_bytes >= 0),
    CONSTRAINT plugin_comics_pages_page_type_known CHECK (page_type IN
        ('story', 'frontCover', 'innerCover', 'roundup', 'advertisement', 'editorial', 'letters', 'preview', 'backCover', 'other', 'deleted')),
    CONSTRAINT plugin_comics_pages_size_positive CHECK (width > 0 AND height > 0)
);
