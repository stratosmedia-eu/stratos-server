<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# The Stratos Media Engine (sme)

**Experimental.** By default, Stratos Media Server (SMS) invokes FFmpeg directly for media probing, remuxing, and transcoding. You can enable the Stratos Media Engine (`sme`) to act as the primary front door for all FFmpeg calls: `sme` executes supported tasks natively (such as fast remuxing and probing) and seamlessly delegates everything else to FFmpeg unchanged. Nothing else about your server setup changes.

## What is sme?

The Stratos Media Engine (`sme`, D-31) is an independent media processing binary. It implements a native API and provides an FFmpeg-compatible command-line interface. When placed in front of FFmpeg, `sme` inspects incoming commands:
- **Served natively:** Supported workloads (such as stream copying, container remuxing, and ffprobe inspection) are processed directly by `sme` with lower overhead.
- **Delegated to FFmpeg:** Any workload with options, filters, or codecs that `sme` does not yet handle natively is passed through to FFmpeg without modification.

## Configuration settings

To enable `sme`, configure the engine type and optionally specify its binary path:

```json
{
  "Stratos": {
    "MediaEngine": {
      "Engine": "sme",
      "SmePath": "/opt/sme/sme"
    }
  }
}
```

Environment variable equivalents:
- `Stratos__MediaEngine__Engine=sme`
- `STRATOS_SME_PATH=/opt/sme/sme` (or `Stratos__MediaEngine__SmePath=/opt/sme/sme`)

### Path resolution

The `SmePath` setting may point directly to the `sme` executable or to the directory containing it. If no path is specified, Stratos resolves `sme` using the following search order:
1. An explicit path set in `SmePath` or the `STRATOS_SME_PATH` environment variable.
2. A bundled `sme` executable in the `sme/` subdirectory next to the server executable.
3. The system `PATH`.

`sme` requires a working FFmpeg toolchain to delegate unsupported tasks. Stratos discovers FFmpeg as usual (via `Ffmpeg:Path` or packaged jellyfin-ffmpeg) and passes the paths to `sme` via the `SME_FFMPEG_PATH` and `SME_FFPROBE_PATH` environment variables.

## FFmpeg fallback

Stratos employs resilient fallback handling so that streaming and media analysis are never interrupted if `sme` fails:

1. **Startup probe fallback:** At server start-up, `SmeSelector` verifies that `sme` is present and responds successfully to `--version` (or `-version`). If `sme` cannot be found or fails to start, Stratos logs a warning and routes all calls directly to FFmpeg:
   - Warning (EventId 2210): Unknown engine name configured (must be `ffmpeg` or `sme`).
   - Warning (EventId 2211): `Engine` is set to `sme`, but the binary was not found.
   - Warning (EventId 2212): `Engine` is set to `sme`, but the executable did not start or answer version checks.
2. **Process start fallback:** If `sme` was verified at startup but fails to launch for an individual command (for example, missing runtime dependency or permissions error), the runner catches the failure, logs a warning (EventId 2206), and immediately executes the original command with FFmpeg directly.
3. **Internal task delegation:** When running, `sme` evaluates the command arguments. If a codec, filter, or container requires features `sme` does not implement, it forwards the command to FFmpeg itself (`mode: fallback`), returning FFmpeg's output and exit code transparently.

## The emergency switch: Engine=ffmpeg

If you experience unexpected behavior or wish to disable `sme` instantly, set `Engine` to `ffmpeg` or remove the `Engine` configuration line, then restart the server:

```json
{
  "Stratos": {
    "MediaEngine": {
      "Engine": "ffmpeg"
    }
  }
}
```

Or via environment variable:
```bash
Stratos__MediaEngine__Engine=ffmpeg
```

When `Engine` is set to `ffmpeg`, Stratos bypasses `SmeSelector` entirely and calls FFmpeg directly without any intermediate wrapper.

## Where SME_REPORT lines appear in the log

Each invocation of `sme` receives a temporary file path via the `SME_REPORT` environment variable. Upon completing a run, `sme` writes a structured report describing whether the operation was handled natively (`mode: served`) or handed off (`mode: fallback`), including the functional family (e.g. `remux`, `probe`, `filter`) and fallback reason.

To ensure fallback reasons can be diagnosed even after temporary files are cleaned up (GAPS #105), the runner logs report information directly to the server log:

- **Run outcome (EventId 2205 / 2207):** Logged at `Information` level:
  ```text
  [INF] Probe run: sme served (probe) (sme 0.1.3)
  [INF] Transcode run: sme handed to FFmpeg (filter: unsupported video filter) (sme 0.1.3)
  ```
  If a run was canceled by a client action (e.g., seeking or stopping playback), EventId 2207 is logged marking the run as stopped.
- **SME report line (EventId 2208):** Before deleting the temporary report file, the runner extracts the final non-empty line of the report file, sanitizes it (truncating before any `/` or `=` character to ensure paths and tokens are never leaked), and logs it at `Information` level:
  ```text
  [INF] Transcode sme report line: {"mode":"fallback","family":"filter","reason":"unsupported video filter"
  ```

Server administrators can search the log for `EventId 2208` or `"sme report line:"` to monitor fallback rates and identify reasons why media was passed to FFmpeg.

## Comparing the two engines

The test script `scripts/sme-compare.sh` remuxes sample files with both FFmpeg and `sme` to compare stream layouts, container durations, HLS segment counts, and stream checksums. Inspection reports are written to `spikes/ENG-SME-01/out/`.
