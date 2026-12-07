<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Plugin: Jellyfin Compatibility (`Stratos.Plugin.JellyfinCompat`)

> **Status (2026-10-26):** Phase 1 built-in plugin (`jellyfin_compat`, enabled by default).
> - Listener & discovery (JFC-01, D-04): Dedicated HTTP port (default 8096, enforced via `CompatPortPolicy`); UDP 7359 LAN discovery responder; Jellyfin version emulation; route tracking in `COMPAT-ROUTES.md`.
> - Authentication & users (JFC-02): Jellyfin auth header and token parsing (`MediaBrowser`, `X-Emby-Token`, `api_key`); mapping of Stratos accounts and profiles to Jellyfin users; `/Users/AuthenticateByName`, `/Users/Public`, `/Users/Me`, `/Users/{id}`, and `/Sessions/Logout`.
> - Browsing (JFC-03, JFC-03c): `BaseItemDto` mapping with N-format GUIDs; `/UserViews`, `/Items`, `/Items/{id}`, `/Shows/{id}/Seasons`, `/Shows/{id}/Episodes`, `/Items/Latest`, `/Items/{id}/Images/{type}`, and `/Items/{id}/Ancestors`.
> - Playback & streaming (JFC-04): `/Items/{id}/PlaybackInfo` device profile evaluation; direct play and HLS stream delivery (`/Videos/{id}/stream`, `/Videos/{id}/master.m3u8`); `/Playback/BitrateTest`.
> - Progress & resume (JFC-05): Playback session reporting (`/Sessions/Playing`, `/Playing/Progress`, `/Playing/Stopped`); `/Users/{id}/Items/Resume` and `/Shows/NextUp`.
> - Regression suite (JFC-06): Replay test suite validating recorded client flows against pinned OpenAPI specifications.

## Overview

The Jellyfin Compatibility plugin implements Jellyfin's client-facing REST API on port 8096, allowing unmodified Jellyfin client apps (such as Android TV, Samsung Tizen, web, and Moonfin) to log in, browse, and stream directly from Stratos.

```
src/sms/plugins/Stratos.Plugin.JellyfinCompat/
  Auth/           Jellyfin authentication handlers and credential schemes
  Browsing/       BaseItemDto translation and browsing queries
  Discovery/      UDP 7359 LAN server discovery responder
  Endpoints/      Mapped Jellyfin API endpoints
  Json/           PascalCase JSON serializers and converters
  Model/          Jellyfin DTO models
  Playback/       PlaybackInfo, direct play, and HLS routing
  Routes/         Route registration and route-table metadata
```
