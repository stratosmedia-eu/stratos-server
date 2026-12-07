<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Developing a client for Stratos

This page is for people who build a client app for Stratos (a player, a TV app, a web app). It covers
how to run a test server, sign in, read the API, play an item, and what the rules are. It does not
cover the server's internals.

> **Status: API preview, not yet in force.** The routes below exist in the server source today. Nothing
> here is a promise yet: the stability rules in section 7 apply only after the owner announces the preview.
> Until then, any route may change. Each section names the code it describes so you can check it.

Placeholders: `<server>` is the address of a Stratos server, for example `https://media.example.org`.
`<email>` and `<password>` are the details of an account on that server.

## 1. Run a test server

You need Docker on a machine you control. The server image is built from this repository.

- Server install and Docker notes: [`docs/admin/install.md`](../admin/install.md) and [`docs/admin/docker.md`](../admin/docker.md).
- The developer script `scripts/dev-deploy.sh` builds the server from a checkout and runs it in a container on
  a test host. It reads the host from environment variables (`STRATOS_DEV_SSH`, `STRATOS_DEV_KEY`, `STRATOS_DEV_PORT`),
  so no address is written into the repository.

The server listens on port 8790 by default. A new server needs the first-run setup
([`docs/admin/first-run-setup.md`](../admin/first-run-setup.md)) before it accepts sign-ins.

## 2. Find the API description

The native API lives under `/api/v1`. Its full description is an OpenAPI document, generated from the code:

```bash
curl -s https://<server>/openapi/v1.json | head -c 300
```

The document is served at `/openapi/v1.json` (`src/sms/Stratos.MediaServer/OpenApi/OpenApiExtensions.cs`).
A copy of the preview document is in [`openapi/`](openapi/v1-preview-2026-10-31.json) (see the changelog, section 10).
A human-readable list of routes is in [`docs/api/README.md`](../api/README.md). An interactive page
(Scalar) is served at `/scalar` on development builds only.

## 3. Sign in and keep the tokens

Sign-in is a JSON `POST`:

```bash
curl -s -X POST https://<server>/api/v1/auth/sign-in \
  -H 'Content-Type: application/json' \
  -d '{"email":"<email>","password":"<password>","device":{"deviceId":"<a new UUIDv7>","name":"My client","client":"my-client","clientVersion":"0.1.0"}}'
```

The answer is a `TokenResponse`: `accessToken`, `expiresAt`, `accountId`, `role`, `profileId` when one is chosen,
and `refreshToken` with `refreshTokenExpiresAt`. A client that sends the header `X-Stratos-Client: web` gets the
refresh token in an HttpOnly cookie instead (browser build only).

- **Access token:** 15 minutes. Send it on every request as `Authorization: Bearer <accessToken>`.
- **Refresh token:** 30 days. Renew with `POST /api/v1/auth/refresh`. Keep it in your platform's secure store and
  send it nowhere else.
- **Profile:** a sign-in is for an account; a viewer then picks a profile. List the profiles with
  `GET /api/v1/accounts/me`, then choose one:

  ```bash
  curl -s -X POST https://<server>/api/v1/auth/profile \
    -H "Authorization: Bearer <accessToken>" -H 'Content-Type: application/json' \
    -d '{"profileId":"<profile id from accounts/me>"}'
  ```

  The body needs `profileId` (an empty body is a 400). A profile with a PIN also needs `"pin":"<pin>"`. The answer is a
  new access token for that profile. If the account has only one profile, the sign-in already returns its `profileId`.
- **Sign-out:** `POST /api/v1/auth/sign-out`.
- **Signing in on a TV without typing a password:** the TV calls `POST /api/v1/auth/device` and shows the code it
  returns; the user approves it on a signed-in device; the TV polls `POST /api/v1/auth/device/token`. The
  `auth.device` capability (section 4) says whether the server offers it. The device code is a secret: never put
  it in a URL or a log.

There are no custom authentication headers. Only the Jellyfin-compatible routes (a separate port, not covered here)
accept other forms.

## 4. Check what the server can do

```bash
curl -s https://<server>/api/v1/system/capabilities
```

The answer is `{ "capabilities": ["hls.fmp4", ...] }`, sorted. This endpoint is anonymous. (A server checked on
2026-10-31 answered `accounts.owner`, `auth.device`, `hls.fmp4`, `subtitles.webvtt` and `trickplay`; the list
changes with the server version, so read it every time.)

- **Check names, never versions.** A missing name means the feature is not there, whatever the version says.
- Names are constants in `src/shared/Stratos.Sdk/Server/CapabilityNames.cs`. A name never changes its meaning. An
  incompatible change gets a new name (for example `hls.fmp4.v2`) next to the old one.

## 5. Browse and play

- Lists: `GET /api/v1/items?type=movie&page=1&pageSize=20&sort=title&order=asc`. `type` takes item kinds in
  camelCase (`movie`, `episode`, ...), not media types: `type=Video` or `type=video` returns nothing, with no error.
  `pageSize` defaults to 20 and is at most 100. The route list is in [`docs/api/README.md`](../api/README.md);
  its filter parameters are in `ItemEndpoints.cs` (`parentId`, `recursive`, `type`, `sort`, `order`, `tag`, `page`, `pageSize`).
  Single items: `GET /api/v1/items/{id}`; the item's `mediaType` says the media type (for example `video`).
- **Device profile (needed for playback-info):** the server has built-in profiles that say what a device can
  play. `GET /api/v1/device-profiles` lists their names (for example `samsung-tizen`, `android-tv-media3`,
  `desktop-mpv`); `GET /api/v1/device-profiles/{name}` returns one. Send the whole object back in the next request.
- Ask how to play an item: `POST /api/v1/items/{id}/playback-info` with a body of the form
  `{"deviceProfile": <the profile object>, "startPositionMs": 0}`. The same item can come back as direct play
  or as HLS, depending on the profile. The answer (`PlaybackInfoResponse`) says the `method` (`directPlay`,
  `directStream`, or a transcode), the `streamUrl`, its `contentType`, when the URL `expiresAt`, the `streams`, and,
  for HLS, a `sessionId`.
- **`streamUrl` is a full URL** built from the address the server saw in your request (for example
  `http://127.0.0.1:8790/...` when you call from the server host). Keep its path and query and join them to the
  address you used for the server; do not build your own.
- **Direct play:** `streamUrl` points at `GET /api/v1/items/{id}/stream`, the original file with HTTP range support.
- **HLS:** `streamUrl` is the master playlist, `GET /api/v1/items/{id}/stream/master.m3u8?session=<sessionId>&token=<token>`.
  It lists the subtitle playlists and one variant, `main/main.m3u8` (in the test run the quality name was
  `main`; take the name from the master playlist, do not assume it). Under it: `{quality}/main.m3u8`, the init segment `{quality}/init.mp4` and the segments
  `{quality}/segment-{n}.m4s`. Every URL the server gives you carries the same `session` and `token` query
  values; pass them on as they are.
- **Stream token:** players request segment URLs without a header, so the server puts a short-lived, single-item
  token in the query string as `token=<value>`. It is the only secret allowed in a URL, it is never an access or
  refresh token, and it expires with the URL. Do not log it. Use the URLs from `playback-info` as they are; do
  not build your own.
- Stop a transcoding session: `DELETE /api/v1/sessions/{id}`.

Music has its own group: `/api/v1/music/...` (artists, albums, tracks, lyrics, playlists, queue).

## 6. Errors

Errors are RFC 9457 Problem Details (`application/problem+json`) with a stable `type` URI, the `status`, a `detail`
and a `traceId`. Read the `type` to decide what to do, not the `detail` text. Some sign-in errors carry a code such
as `deviceSignIn.authorizationPending` (keep polling) or `deviceSignIn.slowDown` (add five seconds). Conventions:
[API conventions](../api/api-conventions.md).

A path that no route answers gets a plain `404 Not Found`, not Problem Details.

## 7. What is stable, and how changes are announced

- The API is versioned in the path: `/api/v1`. A breaking change needs a new version (`/api/v2`).
- **Planned:** for the preview, the video and music parts of `/api/v1` are to be frozen for the first client
  developers, and the other parts are to be marked preview. This is planned for M2; it is not in force yet, and
  the owner announces it.
- Breaking changes are announced ahead, with release notes. D-18 (tentatively accepted) asks for at least one
  month's notice before the release that brings a breaking change. Additions need no notice.
- A retired API version answers `410 Gone` with the `Sunset` and `Link` headers (PRAC-02).

Each preview snapshot is listed in the changelog (section 10).

## 8. Licence and contribution

- **Using the API:** you may use the API from a client under any licence.
- **Copying code:** code copied from Stratos's own client apps is GPL-3.0-only. The server is AGPL-3.0-only; ask the
  owner before copying server code into a client. `Stratos.Sdk` and the plugin abstractions are MIT. Check the header
  of every file you copy.
- **Contributions:** every commit needs a Developer Certificate of Origin sign-off (`git commit -s`). There is no CLA.
- **Contact:** `<contact address, to be set by the owner (GAPS #30)>`.

## 9. Things you can try in an afternoon

1. Sign in with a test account, read `GET /api/v1/accounts/me`, and pick a profile.
2. Read the capabilities and branch on names.
3. List items, open one, and call `playback-info`.
4. Fetch the `master.m3u8` the server returns, then its first segment.

## 10. Changelog

<!-- The main agent adds one entry per preview snapshot. Newest first. -->

- **2026-10-31 · first preview snapshot:** [`openapi/v1-preview-2026-10-31.json`](openapi/v1-preview-2026-10-31.json),
  taken from the test server (OpenAPI 3.1.1, 94 paths). The only change from the served document: the `servers`
  address is replaced by the placeholder `https://<server>/`.
