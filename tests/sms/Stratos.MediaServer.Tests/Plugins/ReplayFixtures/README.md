<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Jellyfin replay fixtures (JFC-06)

Embedded resources of `JellyfinReplayTests` (`Stratos.MediaServer.Tests.csproj` embeds this folder; the tests load
each file by name).

| File | What it is | Provenance |
|---|---|---|
| `jellyfin-openapi-12.4.json.gz` | The official Jellyfin **12.4.0** OpenAPI document, gzip-compressed without change (`gunzip -c … \| sha256sum` gives the SHA-256 below). The tests check our compat responses against its schemas. | `https://api.jellyfin.org/openapi/stable/jellyfin-openapi-12.4.json`, SHA-256 of the uncompressed file `02a6064916b7e08f1f1d8d7ffc1fb1c7623df0e378729fcd7fd353766868036e`. Copyright Jellyfin Contributors, GPL-3.0-only (the server model package at the pinned upstream commit `83d0d0e`, JFC-07). Test data only, never shipped in an MIT package; the row in `UPSTREAM.md` is the record of the copy. A binary file cannot carry a `Derived from:` header, so this note stands in for it (H7054). |
| `moonfin.json`, `tizen.json` | Recorded route sets of Moonfin for Android 2.6.0 and Jellyfin for Tizen 1.1.0, reconstructed from `Routes/observed-routes.tsv` and the owner's device checks (2026-10-16). | Written by Stratos (each file carries its own `provenance` field); no raw traffic, tokens or credentials retained. |

To refresh the OpenAPI fixture when JFC-07 raises the pinned Jellyfin version: download the new stable document, record its
SHA-256 here and in `UPSTREAM.md`, `gzip -9 -n` it (no name or timestamp in the header, so the file is reproducible), and
rename the file to the new version.
