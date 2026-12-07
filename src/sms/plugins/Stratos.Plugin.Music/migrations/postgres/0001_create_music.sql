-- SPDX-License-Identifier: AGPL-3.0-only
-- Copyright (c) Stratos Contributors. See LICENSE in the project root.
--
-- MUS-01: the music data model.
--  * Albums and tracks are items (media_items, kinds 'album' and 'track'); a track's parent is its album. These tables
--    hold what only music has. An album is one release as found in the library; its release group (MusicBrainz) is
--    stored, so the editions of one album can be shown together, but they stay separate albums.
--  * Artists are rows of this plugin, one per library (a library is the visibility boundary, D-13), not items: an
--    artist has no file and no single parent, and appears on albums and tracks through the link tables below.
--  * Classical music: composer, conductor, and performers are roles of a track's artists; work and movement are
--    columns of the track. Nothing is folded into the title.

CREATE TABLE plugin_music_artists (
    id                    uuid        PRIMARY KEY,
    library_id            uuid        NOT NULL REFERENCES libraries (id) ON DELETE CASCADE,
    name                  text        NOT NULL,
    sort_name             text        NOT NULL,
    -- What makes two credits the same artist in one library: 'mb:' and the MusicBrainz artist ID when the tags have
    -- one, else 'name:' and the name in lower case with its white space folded (MusicArtistKey).
    identity_key          text        NOT NULL,
    musicbrainz_artist_id uuid        NULL,
    date_added            timestamptz NOT NULL,
    CONSTRAINT plugin_music_artists_name_not_empty CHECK (name <> ''),
    CONSTRAINT plugin_music_artists_sort_name_not_empty CHECK (sort_name <> ''),
    CONSTRAINT plugin_music_artists_identity_key_known CHECK (identity_key LIKE 'mb:%' OR identity_key LIKE 'name:%')
);

CREATE UNIQUE INDEX plugin_music_artists_library_identity_key ON plugin_music_artists (library_id, identity_key);
CREATE INDEX plugin_music_artists_library_sort_name_idx ON plugin_music_artists (library_id, sort_name, id);

CREATE TABLE plugin_music_albums (
    media_item_id                uuid    PRIMARY KEY,
    library_id                   uuid    NOT NULL,
    -- What makes tracks one album in one library (MUS-02 groups by it): the MusicBrainz release ID when tagged,
    -- else the album artist and the album title, plus the folder for compilations and untagged files.
    grouping_key                 text    NOT NULL,
    -- The album artist credit as shown ('Simon & Garfunkel', 'Various Artists'); the linked artists are below.
    album_artist                 text    NOT NULL,
    -- MusicBrainz primary type in lower case ('album', 'single', 'ep', 'broadcast', 'other'); NULL when not tagged.
    primary_type                 text    NULL,
    is_compilation               boolean NOT NULL,
    -- As precise as the tags are: 'YYYY', 'YYYY-MM', or 'YYYY-MM-DD'. media_items.year is its year.
    release_date                 text    NULL,
    -- The year of the first release of this music (a 2011 remaster of a 1973 album: 1973).
    original_year                integer NULL,
    musicbrainz_release_id       uuid    NULL,
    musicbrainz_release_group_id uuid    NULL,
    CONSTRAINT plugin_music_albums_item_fkey FOREIGN KEY (media_item_id, library_id)
        REFERENCES media_items (id, library_id) ON DELETE CASCADE,
    CONSTRAINT plugin_music_albums_grouping_key_not_empty CHECK (grouping_key <> ''),
    CONSTRAINT plugin_music_albums_album_artist_not_empty CHECK (album_artist <> ''),
    CONSTRAINT plugin_music_albums_primary_type_known
        CHECK (primary_type IN ('album', 'single', 'ep', 'broadcast', 'other')),
    CONSTRAINT plugin_music_albums_release_date_format
        CHECK (release_date ~ '^[0-9]{4}(-[0-9]{2}(-[0-9]{2})?)?$'),
    CONSTRAINT plugin_music_albums_original_year_in_range CHECK (original_year BETWEEN 1 AND 9999)
);

CREATE UNIQUE INDEX plugin_music_albums_library_grouping_key ON plugin_music_albums (library_id, grouping_key);
CREATE INDEX plugin_music_albums_release_group_idx ON plugin_music_albums (musicbrainz_release_group_id)
    WHERE musicbrainz_release_group_id IS NOT NULL;

-- The artists of an album in credit order. Empty for a compilation credited to 'Various Artists'.
CREATE TABLE plugin_music_album_artists (
    album_id  uuid    NOT NULL REFERENCES plugin_music_albums (media_item_id) ON DELETE CASCADE,
    artist_id uuid    NOT NULL REFERENCES plugin_music_artists (id) ON DELETE CASCADE,
    position  integer NOT NULL,
    CONSTRAINT plugin_music_album_artists_pkey PRIMARY KEY (album_id, artist_id),
    CONSTRAINT plugin_music_album_artists_position_not_negative CHECK (position >= 0)
);

CREATE INDEX plugin_music_album_artists_artist_idx ON plugin_music_album_artists (artist_id);

-- The discs of an album that has a name for them ('Live at Wembley'); a disc without a subtitle has no row.
CREATE TABLE plugin_music_discs (
    album_id    uuid    NOT NULL REFERENCES plugin_music_albums (media_item_id) ON DELETE CASCADE,
    disc_number integer NOT NULL,
    subtitle    text    NOT NULL,
    CONSTRAINT plugin_music_discs_pkey PRIMARY KEY (album_id, disc_number),
    CONSTRAINT plugin_music_discs_disc_number_positive CHECK (disc_number >= 1),
    CONSTRAINT plugin_music_discs_subtitle_not_empty CHECK (subtitle <> '')
);

CREATE TABLE plugin_music_tracks (
    media_item_id            uuid    PRIMARY KEY REFERENCES media_items (id) ON DELETE CASCADE,
    -- 1 when the tags name no disc. The track number is media_items.index_number.
    disc_number              integer NOT NULL,
    -- The track artist credit as tagged ('Daft Punk feat. Pharrell Williams'); the linked artists are below.
    artist_credit            text    NULL,
    -- Classical: the work ('Symphony No. 9 in D minor, Op. 125') and the movement ('Presto', 4 of 4).
    work                     text    NULL,
    movement_name            text    NULL,
    movement_number          integer NULL,
    movement_count           integer NULL,
    isrc                     text    NULL,
    musicbrainz_recording_id uuid    NULL,
    musicbrainz_track_id     uuid    NULL,
    CONSTRAINT plugin_music_tracks_disc_number_positive CHECK (disc_number >= 1),
    CONSTRAINT plugin_music_tracks_artist_credit_not_empty CHECK (artist_credit <> ''),
    CONSTRAINT plugin_music_tracks_work_not_empty CHECK (work <> ''),
    CONSTRAINT plugin_music_tracks_movement_name_not_empty CHECK (movement_name <> ''),
    CONSTRAINT plugin_music_tracks_movement_number_positive CHECK (movement_number >= 1),
    CONSTRAINT plugin_music_tracks_movement_count_positive CHECK (movement_count >= 1),
    CONSTRAINT plugin_music_tracks_isrc_format CHECK (isrc ~ '^[A-Z]{2}[A-Z0-9]{3}[0-9]{7}$')
);

-- The artists of a track by role, each role in credit order.
CREATE TABLE plugin_music_track_artists (
    track_id  uuid    NOT NULL REFERENCES plugin_music_tracks (media_item_id) ON DELETE CASCADE,
    artist_id uuid    NOT NULL REFERENCES plugin_music_artists (id) ON DELETE CASCADE,
    role      text    NOT NULL,
    position  integer NOT NULL,
    CONSTRAINT plugin_music_track_artists_pkey PRIMARY KEY (track_id, role, artist_id),
    CONSTRAINT plugin_music_track_artists_role_known
        CHECK (role IN ('artist', 'composer', 'conductor', 'performer', 'lyricist', 'arranger', 'remixer')),
    CONSTRAINT plugin_music_track_artists_position_not_negative CHECK (position >= 0)
);

CREATE INDEX plugin_music_track_artists_artist_idx ON plugin_music_track_artists (artist_id, role);

-- Genres of an album or a track as tagged, in tag order.
CREATE TABLE plugin_music_genres (
    media_item_id uuid    NOT NULL REFERENCES media_items (id) ON DELETE CASCADE,
    position      integer NOT NULL,
    name          text    NOT NULL,
    CONSTRAINT plugin_music_genres_pkey PRIMARY KEY (media_item_id, position),
    CONSTRAINT plugin_music_genres_position_not_negative CHECK (position >= 0),
    CONSTRAINT plugin_music_genres_name_not_empty CHECK (name <> '')
);

CREATE INDEX plugin_music_genres_name_idx ON plugin_music_genres (name);
