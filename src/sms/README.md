<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Media Server (SMS)

> **Status (2026-10-25):** Early development (Phase 1). Headless .NET 10 / ASP.NET Core media server.
> - Database: SQLite (default) and PostgreSQL with provider parity; migrations 0001–0042.
> - Authentication & identity: Ed25519 server keys, accounts, profiles, PINs, invite flow, and phone-approves-TV remote sign-in (AUTH-07).
> - Security: minimal disclosure, scanner traps, temporary hashed IP blocks (0–9999 days, memory-only), and customizable admin door path (SEC-08).
> - System operations: health check endpoint (`/api/v1/health`), diagnostics bundle export (`/api/v1/diagnostics/export`, `stratos diag export`), and status settings (OPS-02 / ADM-04).
> - Content scanning & metadata: multi-folder libraries (local & SMB), metadata retry with exponential backoff (GAPS-101), manual item refresh (`POST /items/{id}/refresh`), and intro skip fingerprinting.
> - Media streaming: direct play with signed tokens, HLS fMP4 sessions, WebVTT subtitle delivery, and Stratos Media Engine (`sme`) front door with FFmpeg fallback.
> - Plugins: Video, Music (EBU R128), Audiobooks (M4B chapters, cue/folder parsers ABK-02), Podcasts (OPML POD-03), Comics (CMX-02 page caching & reading progress), Ebooks (EBK-02 EPUB/PDF progress & delivery), and Photos.
> - Jellyfin compatibility: port 8096 compatibility layer for Jellyfin clients (JFC-01..06, favorites, progress).

## Architecture

Headless server with minimal dependencies, designed for local and remote streaming:

```
src/sms/
  Stratos.MediaServer/       ASP.NET Core host and REST API endpoints
  Stratos.Core/              Domain models, library scanning, metadata retry, and job runners
  Stratos.Core.Database/     Database abstractions and contract tests
  Stratos.Database.Sqlite/   SQLite provider (default) and migrations
  Stratos.Database.Postgres/ PostgreSQL provider and migrations
  Stratos.MediaEngine/       SME / FFmpeg transcoding and streaming pipeline
  Stratos.Storage/           Local filesystem and SMB storage drivers
  plugins/                   Built-in plugins (Video, Music, Audiobooks, Podcasts, Ebooks, Comics)
```
