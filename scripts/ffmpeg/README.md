<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# jellyfin-ffmpeg fetch scripts

These scripts download the pinned portable [jellyfin-ffmpeg](https://github.com/jellyfin/jellyfin-ffmpeg)
release for installs that do not use Docker. Each script checks the archive against the SHA-256 digest
published for that release, then unpacks `ffmpeg` and `ffprobe` into a target folder. If the digest does
not match, the script stops with an error and installs nothing.

The pinned version and the digests are in [`version.txt`](version.txt). Both scripts read it.

## Usage

The default target folder is `src/sms/Stratos.MediaServer/ffmpeg` (the bundled `ffmpeg` folder).
Pass a folder to install somewhere else.

| OS | Command | Platforms |
|---|---|---|
| Linux, macOS | `bash scripts/ffmpeg/fetch-jellyfin-ffmpeg.sh [target-dir]` | Linux x86_64 and arm64, macOS x86_64 and arm64 |
| Windows | `pwsh scripts/ffmpeg/fetch-jellyfin-ffmpeg.ps1 [-TargetDir <path>]` | Windows x64 |

The shell script needs `curl`, `tar`, and `sha256sum` or `shasum`. On macOS it also removes the
quarantine attribute from the two binaries. Any other OS or architecture is rejected.

How Stratos finds `ffmpeg` and `ffprobe` afterwards (discovery order, `STRATOS_FFMPEG_PATH`) and the
other install options are in [`docs/admin/install.md`](../../docs/admin/install.md); they are not
repeated here.

## Moving to a new jellyfin-ffmpeg release

1. Open the release page `https://github.com/jellyfin/jellyfin-ffmpeg/releases/tag/v<version>`
   (the header of `version.txt` links the current one). Read the published SHA-256 values for the
   `portable_<arch>-gpl.tar.xz` assets there. Use the published values; do not hash a download and
   trust that.
2. Change these three places together:
   - [`scripts/ffmpeg/version.txt`](version.txt): `JELLYFIN_FFMPEG_VERSION` and the five digests
     (`SHA256_LINUX64`, `SHA256_LINUXARM64`, `SHA256_MAC64`, `SHA256_MACARM64`, `SHA256_WIN64`), and
     the release URL in the comment.
   - [`Dockerfile`](../../Dockerfile): `ARG JELLYFIN_FFMPEG_VERSION=<version>`.
   - [`Dockerfile`](../../Dockerfile): the two digests, `FFMPEG_SHA256` for `linux64` and for
     `linuxarm64`. The Dockerfile has no macOS or Windows digests.
3. Run the test `VersionPin_ScriptsFfmpegVersionTxt_DefinesVersionAndChecksumsMatchingDockerfile` in
   `tests/sms/Stratos.MediaEngine.Tests/Ffmpeg/FfmpegLocatorTests.cs`. It fails when `version.txt` is
   missing the version or one of the five digests (each must be 64 characters), or when the
   Dockerfile's version or its Linux x64 or arm64 digest differs from `version.txt`.
   It does not compare the macOS and Windows digests with anything, so check those by eye against the
   release page.
