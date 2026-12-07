<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Plugin: Music (`Stratos.Plugin.Music`)

> **Status (2026-10-26):** Phase 2 built-in plugin (`music`, enabled by default).
> - Data model (MUS-01): Dedicated `plugin_music_*` tables (migration 0001 in plugin); albums (release groups), tracks, discs, and multi-artist credit structures.
> - Tags & resolver (MUS-02): Audio tag reading (ID3v2, Vorbis Comments, FLAC, MP4), embedded artwork extraction, folder fallback, and track grouping into albums by album artist and MusicBrainz IDs.
> - Metadata & cover art (MUS-03): MusicBrainz lookups (1 request/s rate limit, cached), Cover Art Archive integration.
> - Loudness & waveforms (MUS-04): EBU R128 track and album loudness analysis (`ebur128`) stored in database; compact waveform peaks per track.
> - Lyrics (MUS-05): Synced and plain lyrics from local `.lrc` files, embedded audio tags, and LRCLIB.
> - Audio streaming decisions (MUS-06): Lossless direct play on local network (`CallerOrigin.IsLocalNetwork`); transcoding to Opus (default) or AAC when remote or constrained by bitrate caps (D-42).
> - API (MUS-07): Endpoints for artists, albums, tracks, genres, recently added/played, and playlists.
> - Planned: Player UI with waveform seek and synced lyrics (MUS-08).

## Overview

The Music plugin manages music libraries, audio metadata tags, album art, loudness normalization, lyrics, and music browsing/playback endpoints.

```
src/sms/plugins/Stratos.Plugin.Music/
  Analysis/       EBU R128 loudness analysis and waveform peaks
  Data/           Database queries and schema migrations
  Grouping/       Track grouping into albums and release groups
  Images/         Embedded cover art extraction stage
  Lyrics/         LRC parser and LRCLIB provider
  Metadata/       MusicBrainz client and tag enrichers
  Model/          Domain models and credit records
  Queries/        Music browsing and playlist queries
  Scanning/       Music scanner and audio item resolver
  Stages/         Music scan stages
  Tags/           Tag reading drivers
```
