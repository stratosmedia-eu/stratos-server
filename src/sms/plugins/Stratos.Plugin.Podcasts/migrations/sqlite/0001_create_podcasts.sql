-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- POD-01: podcasts and their feeds, SQLite's version of migrations/postgres/0001_create_podcasts.sql (the reference;
-- its comments explain the model). Types as in the provider's README: uuid and timestamptz are TEXT, boolean is INTEGER.

CREATE TABLE plugin_podcasts_shows (
    media_item_id     TEXT    NOT NULL PRIMARY KEY,
    library_id        TEXT    NOT NULL,
    feed_url          TEXT    NOT NULL,
    author            TEXT    NULL,
    description       TEXT    NULL,
    language          TEXT    NULL,
    link              TEXT    NULL,
    image_url         TEXT    NULL,
    is_explicit       INTEGER NULL,
    etag              TEXT    NULL,
    last_modified     TEXT    NULL,
    last_refreshed_at TEXT    NULL,
    next_refresh_at   TEXT    NOT NULL,
    failure_count     INTEGER NOT NULL,
    last_error        TEXT    NULL,
    CONSTRAINT plugin_podcasts_shows_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_podcasts_shows_feed_url_http CHECK (feed_url GLOB 'http://*' OR feed_url GLOB 'https://*'),
    CONSTRAINT plugin_podcasts_shows_feed_url_length CHECK (length(feed_url) <= 2048),
    CONSTRAINT plugin_podcasts_shows_is_explicit_is_boolean CHECK (is_explicit IN (0, 1)),
    CONSTRAINT plugin_podcasts_shows_failure_count_not_negative CHECK (failure_count >= 0)
) STRICT;

CREATE UNIQUE INDEX plugin_podcasts_shows_library_feed_url_key ON plugin_podcasts_shows (library_id, feed_url);
CREATE INDEX plugin_podcasts_shows_next_refresh_idx ON plugin_podcasts_shows (next_refresh_at);

CREATE TABLE plugin_podcasts_episodes (
    media_item_id    TEXT    NOT NULL PRIMARY KEY,
    library_id       TEXT    NOT NULL,
    show_id          TEXT    NOT NULL REFERENCES plugin_podcasts_shows (media_item_id) ON DELETE CASCADE,
    guid             TEXT    NOT NULL,
    enclosure_url    TEXT    NOT NULL,
    enclosure_type   TEXT    NULL,
    enclosure_length INTEGER NULL,
    published_at     TEXT    NULL,
    season_number    INTEGER NULL,
    episode_number   INTEGER NULL,
    episode_type     TEXT    NOT NULL,
    is_explicit      INTEGER NULL,
    description      TEXT    NULL,
    link             TEXT    NULL,
    image_url        TEXT    NULL,
    CONSTRAINT plugin_podcasts_episodes_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_podcasts_episodes_guid_not_empty CHECK (guid <> ''),
    CONSTRAINT plugin_podcasts_episodes_enclosure_url_http CHECK (enclosure_url GLOB 'http://*' OR enclosure_url GLOB 'https://*'),
    CONSTRAINT plugin_podcasts_episodes_enclosure_length_positive CHECK (enclosure_length > 0),
    CONSTRAINT plugin_podcasts_episodes_episode_type_known CHECK (episode_type IN ('full', 'trailer', 'bonus')),
    CONSTRAINT plugin_podcasts_episodes_is_explicit_is_boolean CHECK (is_explicit IN (0, 1))
) STRICT;

CREATE UNIQUE INDEX plugin_podcasts_episodes_show_guid_key ON plugin_podcasts_episodes (show_id, guid);
CREATE INDEX plugin_podcasts_episodes_show_published_idx ON plugin_podcasts_episodes (show_id, published_at DESC);
