<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos Plugin: Photos (`Stratos.Plugin.Photos`)

> **Status (2026-10-26):** Phase 3 / Post-v1 built-in plugin (`photos`, disabled by default).
> - Seventh media type (PHOTO-01): Built-in plugin for personal photos and camera videos.
> - Privacy first: Photos never leave the server; no external metadata provider is contacted.
> - Scanning & EXIF: Extraction of date taken, camera make/model, and GPS location from EXIF tags (JPEG and HEIC); albums grouped by folder; timeline queries.
> - Thumbnails & stages: Thumbnail extraction and caching via the image store; dedicated scanning and metadata stages.
> - Activation: Disabled by default (`EnabledByDefault = false`). Enabled on a server via configuration with `Plugins:photos:Enabled=true`.

## Overview

The Photos plugin provides local image and camera video scanning, EXIF metadata reading, album grouping, and timeline endpoints.

```
src/sms/plugins/Stratos.Plugin.Photos/
  Data/           Database access and schema migrations
  Model/          Photo and album models
  Queries/        Photo timeline and album queries
  Reading/        EXIF reader and thumbnail generator
  Scanning/       Photo scanner and item resolver
  Stages/         Photo metadata and image stages
```
