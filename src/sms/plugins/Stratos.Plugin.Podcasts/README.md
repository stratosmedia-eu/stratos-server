<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Plugin: Podcasts (`Stratos.Plugin.Podcasts`)

> **Status (2026-10-26):** Phase 3 built-in plugin (`podcasts`, enabled by default).
> - Feeds & parser (POD-01): `podcast` and `podcastEpisode` item kinds; dedicated `plugin_podcasts_*` tables; RSS 2.0 and Atom parser hardened against hostile XML (no DTD, size bounded); conditional GET (`ETag`, `Last-Modified`); SSRF guard blocking private IP ranges; hosted background refresh worker (`PodcastRefreshWorker`).
> - Discovery (POD-03): Guarded podcast directory search (Apple Podcasts directory API, default-off, no API key required, outside-services disclosure); OPML import and export round-trip codec.
> - Blocked: Subscription ownership, auto-download rules, and episode retention authority (POD-02, blocked on authority and storage decisions; `reports/POD-02.md`).
> - Planned: Personal outbound feeds (POD-04) and client UI (POD-05).

## Overview

The Podcasts plugin provides podcast feed parsing, recurring feed refresh, OPML import/export, and directory discovery.

```
src/sms/plugins/Stratos.Plugin.Podcasts/
  Data/           Database queries and schema migrations
  Discovery/      Guarded directory search client
  Feeds/          Hardened RSS/Atom feed parser and OPML codec
  Model/          Podcast and episode models
  Refresh/        Hosted refresh worker and schedule logic
  Scanning/       Podcast scanner and resolver
```
