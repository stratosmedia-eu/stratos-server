-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- POD-01: podcasts and their feeds.
--  * A podcast is an item (media_items, kind 'podcast') and each episode an item (kind 'podcastEpisode') whose parent is
--    the podcast. Neither has a file until POD-02 downloads one: root_id and path stay NULL, and the episode plays from
--    the publisher's address (enclosure_url). These tables hold what only podcasts have.
--  * The feed's own identifier of an episode (guid) is what a refresh matches on; it is unique within the podcast.
--  * Refresh state per podcast: the validators of the last copy (etag, last_modified, sent back as a conditional GET),
--    when it is due next, and how many refreshes in a row failed (the wait grows with them).

CREATE TABLE plugin_podcasts_shows (
    media_item_id     uuid        PRIMARY KEY,
    library_id        uuid        NOT NULL,
    feed_url          text        NOT NULL,
    author            text        NULL,
    description       text        NULL,
    language          text        NULL,
    link              text        NULL,
    image_url         text        NULL,
    is_explicit       boolean     NULL,
    etag              text        NULL,
    last_modified     text        NULL,
    last_refreshed_at timestamptz NULL,
    next_refresh_at   timestamptz NOT NULL,
    failure_count     integer     NOT NULL,
    last_error        text        NULL,
    CONSTRAINT plugin_podcasts_shows_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_podcasts_shows_feed_url_http CHECK (feed_url LIKE 'http://%' OR feed_url LIKE 'https://%'),
    CONSTRAINT plugin_podcasts_shows_feed_url_length CHECK (length(feed_url) <= 2048),
    CONSTRAINT plugin_podcasts_shows_failure_count_not_negative CHECK (failure_count >= 0)
);

CREATE UNIQUE INDEX plugin_podcasts_shows_library_feed_url_key ON plugin_podcasts_shows (library_id, feed_url);
CREATE INDEX plugin_podcasts_shows_next_refresh_idx ON plugin_podcasts_shows (next_refresh_at);

CREATE TABLE plugin_podcasts_episodes (
    media_item_id    uuid        PRIMARY KEY,
    library_id       uuid        NOT NULL,
    show_id          uuid        NOT NULL REFERENCES plugin_podcasts_shows (media_item_id) ON DELETE CASCADE,
    guid             text        NOT NULL,
    enclosure_url    text        NOT NULL,
    enclosure_type   text        NULL,
    enclosure_length bigint      NULL,
    published_at     timestamptz NULL,
    season_number    integer     NULL,
    episode_number   integer     NULL,
    -- 'full', 'trailer', 'bonus' (itunes:episodeType).
    episode_type     text        NOT NULL,
    is_explicit      boolean     NULL,
    description      text        NULL,
    link             text        NULL,
    image_url        text        NULL,
    CONSTRAINT plugin_podcasts_episodes_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_podcasts_episodes_guid_not_empty CHECK (guid <> ''),
    CONSTRAINT plugin_podcasts_episodes_enclosure_url_http CHECK (enclosure_url LIKE 'http://%' OR enclosure_url LIKE 'https://%'),
    CONSTRAINT plugin_podcasts_episodes_enclosure_length_positive CHECK (enclosure_length > 0),
    CONSTRAINT plugin_podcasts_episodes_episode_type_known CHECK (episode_type IN ('full', 'trailer', 'bonus'))
);

CREATE UNIQUE INDEX plugin_podcasts_episodes_show_guid_key ON plugin_podcasts_episodes (show_id, guid);
CREATE INDEX plugin_podcasts_episodes_show_published_idx ON plugin_podcasts_episodes (show_id, published_at DESC);
