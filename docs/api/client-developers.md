<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Client developers: the Stratos native API

> **Draft, not yet in force.** This page describes the native API (`/api/v1`) for people who build clients.
> The routes below exist in the server source as of 2026-10-26. Nothing here is a promise yet: the
> stability rules apply only after the owner announces the API preview (M2) and the rules in D-18 are
> accepted. Until then, every route may change.

## 1. What is here

- The native API is served at `/api/v1` on the server's main port (8790). Its full description is the
  OpenAPI document at `/openapi/v1.json`, generated from the code (see [README.md](README.md)).
- The Jellyfin-compatible API (port 8096) is **not** covered here. Its routes are listed in the plugin folder
  (`COMPAT-ROUTES.md`).
- Conventions (URLs, JSON camelCase, UUIDv7 ids, milliseconds for durations, Problem Details for errors) are
  in [API conventions](api-conventions.md).

## 2. Accounts, profiles and Sign-in

- An **Account** is a household. A **Profile** is one viewer inside an Account. A client signs an Account in,
  then picks a Profile.
- **Sign-in:** `POST /api/v1/auth/sign-in` returns tokens; `POST /api/v1/auth/refresh` rotates them;
  `POST /api/v1/auth/sign-out` ends the Sign-in; `POST /api/v1/auth/profile` chooses the Profile;
  `POST /api/v1/auth/password` changes the password.
- **Start in this profile** (PROF-11, GAPS #126): `PUT /api/v1/auth/start-profile` with `{ profileId, pin }` checks the PIN once
  and answers `{ startToken }`, bound to this device's Sign-in and that Profile. Keep the token in the platform's secure store
  (never the PIN) and send it as `startToken` to `POST /api/v1/auth/profile` at an app start. It ends with the Sign-in, when the
  Profile's PIN or admin right changes, and on `DELETE /api/v1/auth/start-profile`; a token that no longer counts is answered
  like a wrong PIN (`pin.incorrect`).
- **TV sign-in approved on a phone** (capability `auth.device`, RFC 8628 shape): the TV calls `POST /api/v1/auth/device`
  with its device, shows the `userCode` (`XXXX-XXXX`, also as a QR of `stratos://device-sign-in?server=<id>#<code>`,
  which carries the user code only) and polls `POST /api/v1/auth/device/token` with the `deviceCode` every `intervalMs`.
  The poll answers Problem Details with the code `deviceSignIn.authorizationPending` (wait), `deviceSignIn.slowDown`
  (add five seconds), `deviceSignIn.accessDenied` (stop) or `deviceSignIn.expiredToken` (start again), and the tokens
  once approved, one time. An account admin (a profile that manages the account) looks at the waiting device with
  `POST /api/v1/auth/device/check` and answers with `POST /api/v1/auth/device/approve`; an account with an authenticator
  app also sends its current code (ten wrong codes lock this until the next password sign-in). Codes live
  five minutes. The device code is a secret: never in a URL, a QR code or a log.
- Access tokens are short-lived and go in the `Authorization: Bearer` header. Refresh tokens are kept in the
  client's secure store and never sent with other requests.
- **Signed-in Account:** `GET /api/v1/accounts/me` returns the Account and its Profiles.
- **Profiles:** an Account admin can add, change and remove Profiles under `/api/v1/accounts/me/profiles`, and
  set or unlock a Profile's PIN.
- **Server setup** (first run only): `GET /api/v1/setup/status`, then `POST /api/v1/setup/admin`.

## 3. Libraries, collections and items

- `GET /api/v1/libraries` lists the libraries the Profile may see; `GET /api/v1/libraries/{id}` gives one;
  `GET /api/v1/libraries/{id}/items` lists its items, paged.
- `GET /api/v1/items` lists items; `GET /api/v1/items/latest` gives the newest; `GET /api/v1/items/{id}`
  gives one item with its details; `GET /api/v1/search` searches titles.
- Collections: `GET /api/v1/collections`, `POST /api/v1/collections`, `GET /api/v1/collections/{id}`,
  `PUT /api/v1/collections/{id}`, `DELETE /api/v1/collections/{id}`, image endpoints under
  `/api/v1/collections/{id}/image`, and `GET /api/v1/collections/{id}/play-queue`.
- Home rows: `GET /api/v1/accounts/me/home`, `GET /api/v1/accounts/me/continue` (Continue watching) and
  `GET /api/v1/accounts/me/next-up`.
- Lists are paged with `page` and `pageSize` (default 20, maximum 100). `GET /api/v1/items` takes `sort`
  (`title`, `dateAdded`, `year`, `indexNumber`, `lastPlayed`, `random`; default `title`) and `order`.

## 4. Playback and progress

- **Playback decision:** `POST /api/v1/items/{id}/playback-info` sends the device's profile and returns how
  the item plays: directly, as a direct stream, or transcoded, with a signed URL. Built-in device profiles
  are listed at `GET /api/v1/device-profiles` and `GET /api/v1/device-profiles/{name}`.
- **Direct play:** `GET` and `HEAD /api/v1/items/{id}/stream` serve the original file with HTTP ranges.
- **HLS:** `GET /api/v1/items/{id}/stream/master.m3u8` is the master playlist; the variant playlists,
  initialisation segment and media segments are under the same path. Stop a transcode with
  `DELETE /api/v1/sessions/{id}`.
- **Subtitles:** `GET /api/v1/items/{id}/subtitles/{index}.{format}` (WebVTT and other text formats the
  server offers).
- **Progress:** `POST /api/v1/accounts/me/progress` reports the position in milliseconds;
  `GET /api/v1/accounts/me/progress/{itemId}` reads it; `POST` and `DELETE /api/v1/accounts/me/played/{itemId}`
  mark an item played or unplayed.
- **Trickplay:** `GET /api/v1/items/{id}/trickplay` reads scrub layout; JPEG and WebP sprite sheets are
  served under `/api/v1/items/{id}/trickplay/{index}.jpg` and `.webp`.

## 5. Music

- **Albums & Artists:** `GET /api/v1/music/albums` (paged), `GET /api/v1/music/albums/latest`, `GET /api/v1/music/albums/{id}`,
  `GET /api/v1/music/artists` (paged), `GET /api/v1/music/artists/{id}`, and `GET /api/v1/music/genres`.
- **Playlists & Queue:** `GET /api/v1/music/playlists`, `POST /api/v1/music/playlists`, `GET /api/v1/music/playlists/{id}`,
  `PUT /api/v1/music/playlists/{id}`, `DELETE /api/v1/music/playlists/{id}`, `GET /api/v1/music/queue`, and
  `PUT /api/v1/music/queue`.
- **Tracks & Lyrics:** `GET /api/v1/music/tracks/recent`, `GET /api/v1/music/tracks/{id}`, and
  `GET /api/v1/music/tracks/{id}/lyrics` (LRC / synced text).

## 6. Comics and ebooks

- **Comics:** `GET /api/v1/items/{id}/pages` gives the issue page manifest (`ComicPageManifestDto`);
  `GET /api/v1/items/{id}/pages/{page}` serves a page as WebP. `GET` and `PUT /api/v1/items/{id}/comic-progress`
  reads and saves the profile's reading progress (`ComicReadingProgressDto`).
- **Ebooks:** `GET` and `PUT /api/v1/items/{id}/ebook-progress` reads and saves the profile's reading position
  (`EbookReadingProgressDto`).

## 7. Podcasts discovery

- `POST /api/v1/podcasts/discovery/search`: searches the podcast directory enabled by the server admin.

## 8. Real time

- Events go over a SignalR hub at `/hubs/stratos` (not under `/api/v1`). The hub needs the same bearer token;
  a WebSocket client may send it as `access_token` in the query string, for the hub path only.
- Events a client may see include library scan progress and item changes. The payloads are described in
  the OpenAPI document and in [API conventions](api-conventions.md).

## 9. Errors

- Errors are RFC 9457 Problem Details (`application/problem+json`) with a stable problem `type` URI, the status,
  a `detail` and a `traceId`. The problem types are defined in `Stratos.Sdk` (`ProblemTypes`).

## 10. Versions and change rules (planned)

- The API is versioned in the path (`/api/v1`). A breaking change needs a new version.
- D-18 (tentatively accepted, owner 2026-10-13) says: additions need no notice; a breaking change is announced at
  least one month before the release that brings it, with release notes, a notice in the admin app and a
  message to registered maintainers.
- Planned for M2 (roadmap): the video and music parts of `/api/v1` frozen for the first client developers; the
  rest marked preview. **Not in force yet.** How settled each area is today: [API-STATUS.md](API-STATUS.md).

## 11. Known gaps

- The Account and Sign-in routes still carry older names internally (the code and the route names are being
  reviewed; GAPS #83). Use the routes listed here.
- Response bodies are declared for every operation in the document copied to the TV client (GAPS #79 closed in
  the copy); check the live `/openapi/v1.json` for your server version.
