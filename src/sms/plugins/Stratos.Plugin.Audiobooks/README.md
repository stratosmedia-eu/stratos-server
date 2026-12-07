<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Plugin: Audiobooks (`Stratos.Plugin.Audiobooks`)

> **Status (2026-10-26):** Phase 3 built-in plugin (`audiobooks`, enabled by default).
> - Data model (ABK-01): Dedicated `plugin_audiobooks_*` tables; `audiobook` item kind; author, narrator, series, and series position tracking; millisecond chapter timeline; multi-file books managed via `media_item_parts` in playing order.
> - Resolver & chapters (ABK-02): Chapter extraction from M4B/MP4 chapter markers, ID3v2 chapter frames (`CHAP`/`CTOC`), external `.cue` sheets, and single-file-per-chapter folders; tag reading for author, narrator, and series.
> - Planned: Metadata providers (Audible, Open Library, ABK-03), progress persistence and bookmarks API (ABK-04), and player UI with chapter list, variable speed, and sleep timer (ABK-05).

## Overview

The Audiobooks plugin provides scanning, chapter extraction, series tracking, and playback structures for single-file and multi-file audiobooks.

```
src/sms/plugins/Stratos.Plugin.Audiobooks/
  Data/           Database access and schema migrations
  Enrichment/     Chapter enrichment stages
  Model/          Audiobook details, chapter spans, and credit records
  Scanning/       Audiobook scanner, item resolver, cue parser, and tag readers
```
