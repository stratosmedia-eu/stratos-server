<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Plugin: Comics (`Stratos.Plugin.Comics`)

> **Status (2026-10-26):** Phase 3 built-in plugin (`comics`, enabled by default).
> - Archives & ComicInfo (CMX-01): `comicSeries` and `comicIssue` item kinds; dedicated `plugin_comics_*` tables; CBZ, CBR, CB7, and PDF reading via SharpCompress; natural page sort; hardened `ComicInfo.xml` parser (reading direction, Manga `YesAndRightToLeft` -> RTL, page types, writer/artist credits); archive safety limits against zip bombs and directory traversal (`..`).
> - Page API & progress (CMX-02): WebP page renditions with fixed width buckets (320, 480, 720, 1080, 1440, 2160); LRU disk cache (`ComicPageCache`) trimmed to 512 MB; per-profile comic progress endpoints (`/api/v1/items/{id}/comic-progress`) and Continue Reading integration.
> - Planned: Reader UI supporting single/double page, RTL manga, and webtoon vertical scroll (CMX-03).
> - Blocked: Comic Vine provider (CMX-04, blocked on credential transport in URL query parameters; `reports/CMX-04.md`).

## Overview

The Comics plugin manages comic book and manga archives, metadata extraction from `ComicInfo.xml`, page extraction, WebP caching, and reading progress.

```
src/sms/plugins/Stratos.Plugin.Comics/
  Collections/    Comic collection grouping
  Data/           Database access and schema migrations
  Model/          Comic issue, page metadata, and ComicInfo models
  Queries/        Comic browsing and reading progress queries
  Reading/        Archive reader, ComicInfo XML parser, and page extractor
  Scanning/       Comic scanner and item resolver
  Stages/         Comic scan and metadata stages
```
