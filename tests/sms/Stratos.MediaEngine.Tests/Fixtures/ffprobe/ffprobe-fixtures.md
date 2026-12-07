# ffprobe Golden Fixtures (ENG-F1)

This directory contains golden fixture JSON files generated from real, synthetic media files by `ffprobe`
(`ffprobe -v error -print_format json -show_format -show_streams -show_chapters <file>`).

These golden fixtures feed the `Stratos.MediaEngine` probe parser tests (**ENG-03**). Probe parser tests run directly against these committed JSON outputs; no real media files or running FFmpeg processes are required during unit testing.

## Toolchain Information

- **ffprobe version:** `ffprobe version 6.1.1-3ubuntu5 Copyright (c) 2007-2023 the FFmpeg developers`
- **ffmpeg version:** `ffmpeg version 6.1.1-3ubuntu5 Copyright (c) 2000-2023 the FFmpeg developers`
- **Build configuration:** `--prefix=/usr --enable-gpl --enable-libx264 --enable-libx265 --enable-libmp3lame --enable-libass ...`
- **Generation script:** `scripts/make-ffprobe-fixtures.sh`

Every synthetic media file is strictly under 1 MB, generated using FFmpeg (`lavfi` test sources and sine tones), and never downloaded.

---

## Fixture Inventory & Summary Table

| Fixture | Container | Duration (ms) | Video Codec / Profile / Level / Res / Rate | Audio Streams (Codec, Channels, Lang, Default) | Subtitles (Codec, Lang, Default) | Chapters | Size |
|---|---|---|---|---|---|---|---|
| `h264_aac.mp4` | `mov,mp4,m4a,3gp,3g2,mj2` | 3,000 ms | H.264 (Constrained Baseline, level 12), 320x180, 24 fps, progressive | 1: AAC mono, `und`, default | None | None | 249,170 B (~243 KB) |
| `h264_aac.mkv` | `matroska,webm` | 3,021 ms | H.264 (Constrained Baseline, level 12), 320x180, 24 fps, progressive | 1: AAC mono, `und`, not default | None | None | 248,524 B (~243 KB) |
| `hevc_aac.mkv` | `matroska,webm` | 3,021 ms | HEVC (Main, level 60), 320x180, 24 fps, progressive | 1: AAC mono, `und`, not default | None | None | 102,875 B (~101 KB) |
| `two_audio_tracks.mkv` | `matroska,webm` | 3,021 ms | H.264 (Constrained Baseline, level 12), 320x180, 24 fps, progressive | 2: AAC mono (`eng`, default); AAC mono (`hrv`, not default) | None | None | 274,089 B (~268 KB) |
| `subtitles_srt_ass.mkv` | `matroska,webm` | 2,517 ms | H.264 (Constrained Baseline, level 12), 320x180, 24 fps, progressive | 1: AAC mono, `und`, not default | 2: `subrip` (`eng`, default); `ass` (`hrv`, not default) | None | 206,811 B (~202 KB) |
| `chapters.mkv` | `matroska,webm` | 3,021 ms | H.264 (Constrained Baseline, level 12), 320x180, 24 fps, progressive | 1: AAC mono, `und`, not default | None | 3 chapters | 248,698 B (~243 KB) |
| `video_no_audio.mp4` | `mov,mp4,m4a,3gp,3g2,mj2` | 3,000 ms | H.264 (Constrained Baseline, level 12), 320x180, 24 fps, progressive | None | None | None | 222,943 B (~218 KB) |
| `audio_only.flac` | `flac` | 3,000 ms | None | 1: FLAC mono, 48kHz, `und`, not default | None | None | 47,631 B (~47 KB) |
| `audio_mp3_cover.mp3` | `mp3` | 3,030 ms | MJPEG 120x120 (attached pic) | 1: MP3 mono, 44.1kHz, `und`, not default | None | None | 49,350 B (~48 KB) |
| `rotation_90.mp4` | `mov,mp4,m4a,3gp,3g2,mj2` | 3,000 ms | H.264 (Constrained Baseline, level 12), 320x180, 24 fps, rotation 90° | 1: AAC mono, `und`, default | None | None | 249,170 B (~243 KB) |
| `interlaced.mkv` | `matroska,webm` | 3,021 ms | H.264 (Main, level 21), 320x180, 25 fps, field order `tb` (interlaced) | 1: AAC mono, `und`, not default | None | None | 371,538 B (~363 KB) |
| `fps_23_976.mkv` | `matroska,webm` | 3,021 ms | H.264 (Constrained Baseline, level 12), 320x180, 24000/1001 fps (~23.976) | 1: AAC mono, `und`, not default | None | None | 246,470 B (~241 KB) |
| `fps_29_97.mkv` | `matroska,webm` | 3,021 ms | H.264 (Constrained Baseline, level 13), 320x180, 30000/1001 fps (~29.97) | 1: AAC mono, `und`, not default | None | None | 295,636 B (~289 KB) |
| `truncated.mkv` | `matroska,webm` | 3,021 ms | H.264 (Constrained Baseline, level 12), 320x180, 24 fps | 1: AAC mono, `und`, not default | None | 3 chapters | 15,000 B (~15 KB) |

---

## Fixture Details & Generator Commands

For all fixtures below, the standard ffprobe extraction command is:
```bash
ffprobe -v error -print_format json -show_format -show_streams -show_chapters <file> > <file>.ffprobe.json
```

### 1. `h264_aac.mp4`
- **JSON fixture:** `h264_aac.mp4.ffprobe.json`
- **Focus:** Baseline H.264 video with AAC audio in an ISO Base Media File Format (MP4) container.
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest h264_aac.mp4
  ```
- **What a person reads:**
  - Container: `mov,mp4,m4a,3gp,3g2,mj2`
  - Duration: 3,000 ms
  - Video stream #0: codec `h264`, profile `Constrained Baseline`, level `12`, 320x180, `r_frame_rate: 24/1`, `avg_frame_rate: 24/1`, `field_order: progressive`
  - Audio stream #1: codec `aac`, channels 1 (`mono`), sample rate 48000 Hz, disposition `default: 1`

### 2. `h264_aac.mkv`
- **JSON fixture:** `h264_aac.mkv.ffprobe.json`
- **Focus:** Baseline H.264 video with AAC audio in a Matroska (MKV) container.
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest h264_aac.mkv
  ```
- **What a person reads:**
  - Container: `matroska,webm`
  - Duration: 3,021 ms
  - Video stream #0: codec `h264`, profile `Constrained Baseline`, level `12`, 320x180, `r_frame_rate: 24/1`, `avg_frame_rate: 24/1`
  - Audio stream #1: codec `aac`, channels 1 (`mono`), sample rate 48000 Hz, disposition `default: 0`

### 3. `hevc_aac.mkv`
- **JSON fixture:** `hevc_aac.mkv.ffprobe.json`
- **Focus:** HEVC / H.265 video stream probing.
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx265 -pix_fmt yuv420p -preset ultrafast -x265-params log-level=error \
    -c:a aac -b:a 64k -shortest hevc_aac.mkv
  ```
- **What a person reads:**
  - Container: `matroska,webm`
  - Duration: 3,021 ms
  - Video stream #0: codec `hevc`, codec long name `H.265 / HEVC (High Efficiency Video Coding)`, profile `Main`, level `60`, 320x180, 24 fps
  - Audio stream #1: codec `aac`, channels 1 (`mono`), sample rate 48000 Hz

### 4. `two_audio_tracks.mkv`
- **JSON fixture:** `two_audio_tracks.mkv.ffprobe.json`
- **Focus:** Multiple audio tracks with ISO 639-2 language tags and explicit default disposition.
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -f lavfi -i "sine=frequency=880:sample_rate=48000:duration=3" \
    -map 0:v -map 1:a -map 2:a \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k \
    -metadata:s:a:0 language=eng -metadata:s:a:0 title="English" \
    -metadata:s:a:1 language=hrv -metadata:s:a:1 title="Hrvatski" \
    -disposition:a:0 default -disposition:a:1 0 \
    -shortest two_audio_tracks.mkv
  ```
- **What a person reads:**
  - Container: `matroska,webm`
  - Video stream #0: `h264`, 320x180
  - Audio stream #1: codec `aac`, language `eng`, title `English`, disposition `default: 1`
  - Audio stream #2: codec `aac`, language `hrv`, title `Hrvatski`, disposition `default: 0`

### 5. `subtitles_srt_ass.mkv`
- **JSON fixture:** `subtitles_srt_ass.mkv.ffprobe.json`
- **Focus:** Embedded subtitle streams supporting both SubRip (`subrip`) and Advanced SubStation Alpha (`ass`).
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -i en.srt -i hr.ass \
    -map 0:v -map 1:a -map 2:0 -map 3:0 \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k \
    -c:s:0 srt -c:s:1 ass \
    -metadata:s:s:0 language=eng -metadata:s:s:0 title="English SRT" \
    -metadata:s:s:1 language=hrv -metadata:s:s:1 title="Hrvatski ASS" \
    -shortest subtitles_srt_ass.mkv
  ```
- **What a person reads:**
  - Video stream #0: `h264`
  - Audio stream #1: `aac`
  - Subtitle stream #2: codec `subrip`, language `eng`, title `English SRT`, disposition `default: 1`
  - Subtitle stream #3: codec `ass`, language `hrv`, title `Hrvatski ASS`, disposition `default: 0`

### 6. `chapters.mkv`
- **JSON fixture:** `chapters.mkv.ffprobe.json`
- **Focus:** Matroska chapter extraction (timebase, start, end, tags).
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -i chapters.ffmeta \
    -map 0:v -map 1:a -map_metadata 2 -map_chapters 2 \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest chapters.mkv
  ```
- **What a person reads:**
  - Chapters list: 3 items
    1. ID 0: start 0 ms, end 1,000 ms, title `Chapter 1 - Intro`
    2. ID 1: start 1,000 ms, end 2,000 ms, title `Chapter 2 - Middle`
    3. ID 2: start 2,000 ms, end 3,000 ms, title `Chapter 3 - Outro`

### 7. `video_no_audio.mp4`
- **JSON fixture:** `video_no_audio.mp4.ffprobe.json`
- **Focus:** Video container with zero audio streams (`-an`), verifying probe handles missing audio gracefully.
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -an video_no_audio.mp4
  ```
- **What a person reads:**
  - Streams: 1 stream only (video `h264`)
  - No audio streams present

### 8. `audio_only.flac`
- **JSON fixture:** `audio_only.flac.ffprobe.json`
- **Focus:** Audio-only lossless container (FLAC) with metadata tags and no video stream.
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:a flac -metadata title="Sine 440Hz" -metadata artist="Stratos Test" audio_only.flac
  ```
- **What a person reads:**
  - Container: `flac`
  - Duration: 3,000 ms
  - Streams: 1 stream only (audio `flac`, 48000 Hz, `bits_per_raw_sample: 16`, channels 1)
  - Tags: `TITLE=Sine 440Hz`, `ARTIST=Stratos Test`

### 9. `audio_mp3_cover.mp3`
- **JSON fixture:** `audio_mp3_cover.mp3.ffprobe.json`
- **Focus:** MP3 audio file with an embedded cover art image marked with `attached_pic: 1`.
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "sine=frequency=440:sample_rate=44100:duration=3" \
    -i cover.jpg -map 0:a -map 1:v \
    -c:a libmp3lame -b:a 128k -c:v mjpeg \
    -metadata:s:v title="Album cover" -metadata:s:v comment="Cover (front)" \
    -disposition:v attached_pic -id3v2_version 3 \
    -metadata title="MP3 with Cover" -metadata artist="Stratos Test" \
    audio_mp3_cover.mp3
  ```
- **What a person reads:**
  - Container: `mp3`
  - Audio stream #0: codec `mp3`, sample rate 44100 Hz, channels 1
  - Video stream #1: codec `mjpeg`, 120x120, disposition `attached_pic: 1`

### 10. `rotation_90.mp4`
- **JSON fixture:** `rotation_90.mp4.ffprobe.json`
- **Focus:** Video with Display Matrix rotation side data (90° clockwise rotation), typical of smartphone recordings.
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast -c:a aac -b:a 64k -shortest temp_rot.mp4
  ffmpeg -hide_banner -loglevel error -y \
    -display_rotation:v:0 90 -i temp_rot.mp4 -c copy rotation_90.mp4
  rm -f temp_rot.mp4
  ```
- **What a person reads:**
  - Video stream #0: codec `h264`, 320x180
  - Side data: `side_data_type: Display Matrix`, `rotation: 90`

### 11. `interlaced.mkv`
- **JSON fixture:** `interlaced.mkv.ffprobe.json`
- **Focus:** Interlaced video detection via `field_order`.
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=25:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -flags +ildct+ilme -top 1 \
    -c:a aac -b:a 64k -shortest interlaced.mkv
  ```
- **What a person reads:**
  - Video stream #0: codec `h264`, `field_order: tb` (top-field first / interlaced)

### 12. `fps_23_976.mkv`
- **JSON fixture:** `fps_23_976.mkv.ffprobe.json`
- **Focus:** Fractional broadcast frame rate 23.976 fps (`24000/1001`).
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24000/1001:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest fps_23_976.mkv
  ```
- **What a person reads:**
  - Video stream #0: `r_frame_rate: 24000/1001`, `avg_frame_rate: 24000/1001` (~23.976 fps)

### 13. `fps_29_97.mkv`
- **JSON fixture:** `fps_29_97.mkv.ffprobe.json`
- **Focus:** Fractional NTSC frame rate 29.97 fps (`30000/1001`).
- **Generator command:**
  ```bash
  ffmpeg -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=30000/1001:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest fps_29_97.mkv
  ```
- **What a person reads:**
  - Video stream #0: `r_frame_rate: 30000/1001`, `avg_frame_rate: 30000/1001` (~29.97 fps)

### 14. `truncated.mkv`
- **JSON fixture:** `truncated.mkv.ffprobe.json`
- **Focus:** Deliberately truncated media file (15,000 bytes cut from `chapters.mkv`), testing ffprobe's resilience on corrupted / incomplete files.
- **Generator command:**
  ```bash
  head -c 15000 chapters.mkv > truncated.mkv
  ```
- **What a person reads:**
  - Container: `matroska,webm`, file size reported as 15,000 bytes
  - ffprobe recovers stream descriptors and chapters from the initial clusters while emitting `File ended prematurely` to stderr.

---

## Verification & Regeneration

To regenerate all fixtures and confirm byte-for-byte reproducibility:

```bash
# 1. Regenerate in a clean directory
bash scripts/make-ffprobe-fixtures.sh --force /tmp/test-media /tmp/test-fixtures

# 2. Compare against committed fixtures
diff -u tests/sms/Stratos.MediaEngine.Tests/Fixtures/ffprobe /tmp/test-fixtures
```
Zero diff output indicates 100% deterministic reproducibility.

---

## Added by ENG-03 (HDR and surround)

Same ffprobe (6.1.1) and extraction command as above. The media files are not committed. Not covered: Dolby Vision and HDR10+ (no encoder here); the parser tests use hand-written side data for those and say so.

| Fixture | Container | Duration (ms) | Video | Audio |
|---|---|---|---|---|
| `hdr10_hevc_ac3_51.mkv` | `matroska,webm` | ~2,000 | HEVC Main 10, 320x180, PQ (`smpte2084`), BT.2020 | AC-3, 6 channels, layout `5.1(side)` |
| `hlg_hevc.mkv` | `matroska,webm` | ~2,000 | HEVC Main 10, 320x180, HLG (`arib-std-b67`), BT.2020 | None |

```bash
ffmpeg -y -f lavfi -i testsrc2=size=320x180:rate=24:duration=2 -f lavfi -i sine=frequency=440:duration=2 \
  -vf format=yuv420p10le -c:v libx265 -x265-params "colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:master-display=G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1):max-cll=1000,400:hdr10=1:repeat-headers=1:log-level=error" \
  -c:a ac3 -ac 6 -b:a 384k hdr10_hevc_ac3_51.mkv
ffmpeg -y -f lavfi -i testsrc2=size=320x180:rate=24:duration=2 -vf format=yuv420p10le -c:v libx265 \
  -x265-params "colorprim=bt2020:transfer=arib-std-b67:colormatrix=bt2020nc:log-level=error" hlg_hevc.mkv
```

## Added for VID-08.4 (stream details)

`hvc1_hdr10.mp4.ffprobe.json` is the probe of `hvc1_hdr10.mp4` (HEVC with the `hvc1` tag, 10-bit 4:2:0, BT.2020 with PQ, limited range, 1 reference frame; AAC 5.1 audio). Made with:

```bash
ffmpeg -y -f lavfi -i testsrc=duration=1:size=320x240:rate=24 -f lavfi -i sine=frequency=440:duration=1 \
  -c:v libx265 -pix_fmt yuv420p10le -x265-params "colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:range=limited:log-level=error" \
  -tag:v hvc1 -c:a aac -ac 6 -movflags +faststart hvc1_hdr10.mp4
ffprobe -v error -print_format json -show_streams -show_format hvc1_hdr10.mp4 > hvc1_hdr10.mp4.ffprobe.json
```
