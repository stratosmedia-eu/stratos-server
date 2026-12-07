# Converting for devices (remux and transcode)

When a device cannot play a file as it is, `playback-info` (STR-02) answers `directStream` (the video copied into
HLS, the audio copied or converted) or `transcode` (the video converted to H.264 in software), and the server runs
FFmpeg for that playback (STR-03). It needs FFmpeg with `libx264` and the AAC encoder; distribution packages have both.
Without FFmpeg the answer is `422 playback.transcodeUnavailable` and only direct play works.

## What happens

- Each playback that is converted is a **session** with its own folder in `<CacheDir>/transcodes/`. FFmpeg writes
  fragmented-MP4 segments there; the player gets an HLS playlist that lists the whole film, so it can seek anywhere.
  A segment far from what FFmpeg is writing (a seek) starts FFmpeg again at that segment.
- A device has one session at a time: starting another (other film, other audio track) stops the one before.
- A session ends when the app stops it (`DELETE /api/v1/sessions/{id}`), when nobody asked for it for the idle time,
  or when the server stops. Its folder is deleted then; folders left from a crash are deleted at the next start.
- HDR video that is converted is tone-mapped to SDR. Image subtitles (PGS, DVD) the device cannot draw are drawn into
  the video; text subtitles that would have to be drawn in are not supported yet (the answer is `422`).

## Settings (`Stratos:Hls`)

| Setting | Default | What it does |
|---------|---------|--------------|
| `SegmentSeconds` | `6` | Length of a segment, 2 to 30. |
| `IdleTimeoutSeconds` | `600` | A session nobody asks for this long is stopped (a long pause: the app asks again). |
| `SegmentWaitSeconds` | `30` | How long a request waits for a segment FFmpeg is still writing; then `503` with `Retry-After`. |
| `MaxSegmentsAhead` | `4` | How far ahead of the last finished segment a request may be before it counts as a seek. |
| `MaxSessions` | `8` | Sessions at once; one more is `429 playback.serverBusy`. FFmpeg's own limit `Ffmpeg:MaxParallelTranscodes` (4) applies too. |

## Known limits of this first version

- With the video copied, a segment can only start at a keyframe of the file, so the playlist's 6-second grid is
  approximate and a seek may land a few seconds off.
- FFmpeg runs ahead to the end of the film; the session's folder can hold the whole film for a while (it is deleted
  with the session).
- Hardware encoding, HEVC output and several quality variants come in Phase 2 (TRN). For configuring GPU passthrough for jellyfin-ffmpeg across Docker, Proxmox LXC, Unraid, and Synology, see [gpu-passthrough.md](gpu-passthrough.md).
