<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Plugin: Video (`Stratos.Plugin.Video`)

> **Status (2026-10-26):** Phase 1 built-in plugin (`video`, enabled by default).
> - Item resolver & naming parser (VID-01, GAPS #38, #51): Movies (`Title (Year)`, `{tmdb-...}` / `{imdb-...}` id tags, multi-part, editions), TV patterns (`Show/Season 01/S01E02`, `1x02`, multi-episode, specials Season 0), disc folders (`VIDEO_TS`, `BDMV`), extras and sample files ignored, and anime naming heuristics (OVA/OAD/specials, absolute numbering). Pure parser with extensive data-driven tests.
> - TMDb metadata provider (VID-02): Movie, series, season, and episode details; multi-country certifications (D-13); in-memory cache capped at 90 days; user-supplied TMDb API key via admin listener (`/api/v1/system/metadata-providers/tmdb`, encrypted store, D-08); rate limiting via HTTP resilience handler. (Open: client TMDb logo pending owner decision).
> - Local metadata (VID-03): Local `.nfo` reader (Kodi format, MPAA rating) and local artwork (`poster.jpg`, `fanart.jpg`, `folder.jpg`) prioritized over remote data.
> - Images & BlurHash (VID-04): Cached artwork in CacheDir, SkiaSharp resizing (WebP/JPEG), BlurHash computation per image, and `GET /api/v1/items/{id}/images/{type}` with ETags and cache headers.
> - Native item endpoints (VID-05): Item detail (`GET /api/v1/items/{id}`), paged/filtered browsing (`GET /api/v1/items`), Recently Added (`/items/latest`), and title search (`/search?q=`).
> - Ordering, parts and versions (VID-06): Ordering by `index_number` (migration 0014); multi-part films and editions stored in `media_item_parts` (migration 0015).
> - Text metadata & genres (VID-07): Overview, tagline, genres (`media_item_genres`), and ratings stored and served on item detail (migration 0036).

## Overview

The Video plugin provides domain-specific item resolution, metadata extraction, artwork management, and browsing queries for movies, series, seasons, and episodes.

```
src/sms/plugins/Stratos.Plugin.Video/
  Collections/    Collection grouping logic
  Images/         Video images scan stage
  Metadata/       TMDb metadata provider, enrichers, and local .nfo reader
  Naming/         Path and file naming parser
  People/         Cast and crew metadata mapping
  Scanning/       Video scanner, item resolver, and disc folder handling
  Subtitles/      Subtitle file detection and track mapping
  Texts/          Video text and genre metadata storage stage
```
