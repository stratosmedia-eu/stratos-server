<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# API status (2026-11-05)

**Locked (frozen): none.** No part of `/api/v1` is frozen yet. The freeze comes with the API preview (M2): the video and
music parts frozen for the first client developers, the rest marked preview, under the change rules of D-18 (see
[client-developers.md](client-developers.md) §10). Until the owner announces it, every route may change.

This page says how settled each area is **in practice**, measured by the last change to its endpoint file
(`src/sms/Stratos.MediaServer/Endpoints`, plugin `Endpoints` folders). It is a guide for picking the freeze set, not a
promise. Regenerate the numbers with:

```bash
for f in src/sms/Stratos.MediaServer/Endpoints/*.cs src/sms/plugins/*/Endpoints/*.cs; do echo "$(git log -1 --format=%cs -- "$f") $(basename "$f" .cs)"; done | sort
```

## Settled: no route change for two weeks or more (last change 2026-10-18 to 2026-10-22)

Candidates for the M2 freeze.

| Area | Endpoint files |
|------|----------------|
| Images, trickplay, subtitles (files) | `ImageEndpoints`, `TrickplayEndpoints`, `SubtitleEndpoints` |
| Playback decisions | `PlaybackEndpoints` |
| Collections, home videos, photos, apps | `CollectionEndpoints`, `HomeVideoEndpoints`, `PhotoEndpoints`, `AppEndpoints` |
| Jellyfin-compatible API (port 8096) | `Compat*` browse, image, startup, trickplay, subtitle, the route table (outside `/api/v1`, D-04) |

## Quiet: one or two changes since 2026-10-22, none in the last week

Close to settled; check the last change before freezing.

| Area | Endpoint files |
|------|----------------|
| Progress and home rows | `ProgressEndpoints`, `HomeEndpoints` |
| Jobs, plugins, outside services, remote admin, store, invites | `JobEndpoints`, `PluginEndpoints`, `OutsideServiceEndpoints`, `RemoteAdminEndpoints`, `StoreEndpoints`, `InviteEndpoints` |
| Metadata providers, podcast discovery | `MetadataProviderEndpoints`, `PodcastDiscoveryEndpoints` |
| Device sign-in, setup, admin paths, scanner blocks | `DeviceSignInEndpoints`, `SetupEndpoints`, `AdminPathEndpoints`, `ScannerBlockEndpoints` |
| Ebooks, comics | `EbookEndpoints`, `ComicEndpoints` |
| Ratings | `RatingEndpoints`, `RatingCountrySettingEndpoints`, `RatingGroupEndpoints` |
| Music, people | `MusicEndpoints`, `PeopleEndpoints`, `PersonEndpoints` |

## Still changing: changed in the last week

Not ready to freeze.

| Area | Endpoint files | Why |
|------|----------------|-----|
| Sign-in and accounts | `AuthEndpoints`, `AccountEndpoints`, `MyAccountEndpoints`, `RefreshCookie` | Start tokens, cookie mode, account preferences (subtitle style, shell layout) |
| Items, libraries | `ItemEndpoints`, `LibraryEndpoints` | Detail and season pages, library refresh |
| Streaming | `StreamEndpoints`, `HlsEndpoints` | sme engine work, seek and restart behaviour |
| Status and Dashboard | `StatusEndpoints`, `SystemEndpoints` | New admin endpoints (resources, bandwidth, activity) on 2026-11-05 |
| Watchlist, avatars, shell menu, storage places | `WatchlistEndpoints`, `AvatarEndpoints`, `ShellMenuEndpoints`, `StoragePlacesEndpoints` | Profile and shell work |

## What would lock the first part

1. The owner announces the API preview (M2) and accepts D-18's change rules.
2. The video and music read routes (items, libraries, playback, streaming, images, subtitles, trickplay, progress) get a
   contract test that fails on any change to their OpenAPI shape.
3. `docs/api` is regenerated from that state and this page marks those rows **Frozen**.
