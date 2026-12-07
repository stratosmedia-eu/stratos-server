<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Plugin: Ebooks (`Stratos.Plugin.Ebooks`)

> **Status (2026-10-26):** Phase 3 built-in plugin (`ebooks`, enabled by default).
> - Parsing & metadata (EBK-01): `ebook` item kind; dedicated `plugin_ebooks_*` tables; EPUB reading via `System.IO.Compression` (OPF metadata, EPUB 3 nav and EPUB 2 NCX, cover extraction via manifest properties and meta tags); PDF basic metadata from uncompressed XMP packets; archive safety limits against zip bombs and directory traversal (`..`).
> - Delivery & reading progress (EBK-02): Ebook streaming and download with Range headers and stream tokens; per-profile reading progress endpoint (`/api/v1/items/{id}/ebook-progress`) storing EPUB CFI or PDF percentage; Continue Reading integration.
> - Planned: Metadata providers (Open Library, Google Books, EBK-01.2) and Reader UI (EBK-03).

## Overview

The Ebooks plugin handles EPUB and PDF document scanning, metadata parsing, cover extraction, document streaming, and reading position persistence.

```
src/sms/plugins/Stratos.Plugin.Ebooks/
  Data/           Database access and schema migrations
  Model/          Ebook models and progress records
  Queries/        Ebook browsing and progress queries
  Reading/        EPUB archive reader, OPF metadata parser, and PDF XMP reader
  Scanning/       Ebook scanner and item resolver
  Stages/         Ebook scan and cover reader stages
```
