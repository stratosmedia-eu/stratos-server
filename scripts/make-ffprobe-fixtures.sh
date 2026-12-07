#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
#
# ENG-F1: generates a comprehensive set of synthetic media test files and their exact
# ffprobe JSON golden fixture files for Stratos.MediaEngine probing tests (ENG-03).
#
# Every media file is generated with FFmpeg (never downloaded) and is strictly under 1 MB.
# Output JSON files are saved to tests/sms/Stratos.MediaEngine.Tests/Fixtures/ffprobe/.
#
# Usage: scripts/make-ffprobe-fixtures.sh [--force] [media-dir] [fixtures-dir]
#   media-dir    default: test-media/ffprobe in the repository root (git-ignored)
#   fixtures-dir default: tests/sms/Stratos.MediaEngine.Tests/Fixtures/ffprobe
#   --force      regenerate files that already exist
#
# FFmpeg and ffprobe are taken from $STRATOS_FFMPEG_PATH (a directory or executable), else PATH.
set -euo pipefail

force=0
media_dir=""
fixtures_dir=""

positional=()
for arg in "$@"; do
  case "$arg" in
    --force) force=1 ;;
    -h|--help)
      sed -n '2,17p' "$0" | sed 's/^# \{0,1\}//'
      exit 0
      ;;
    *) positional+=("$arg") ;;
  esac
done

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
if [[ ${#positional[@]} -ge 1 ]]; then
  media_dir="${positional[0]}"
else
  media_dir="$root/test-media/ffprobe"
fi

if [[ ${#positional[@]} -ge 2 ]]; then
  fixtures_dir="${positional[1]}"
else
  fixtures_dir="$root/tests/sms/Stratos.MediaEngine.Tests/Fixtures/ffprobe"
fi

ffmpeg="ffmpeg"
ffprobe="ffprobe"
if [[ -n "${STRATOS_FFMPEG_PATH:-}" ]]; then
  if [[ -d "$STRATOS_FFMPEG_PATH" ]]; then
    ffmpeg="$STRATOS_FFMPEG_PATH/ffmpeg"
    ffprobe="$STRATOS_FFMPEG_PATH/ffprobe"
  else
    ffmpeg="$STRATOS_FFMPEG_PATH"
    ffprobe="$(dirname "$STRATOS_FFMPEG_PATH")/ffprobe"
  fi
fi

command -v "$ffmpeg" >/dev/null || { echo "FFmpeg not found. Install it or set STRATOS_FFMPEG_PATH." >&2; exit 1; }
command -v "$ffprobe" >/dev/null || { echo "ffprobe not found next to FFmpeg or on PATH." >&2; exit 1; }

mkdir -p "$media_dir"
mkdir -p "$fixtures_dir"

encoders="$("$ffmpeg" -hide_banner -encoders 2>/dev/null)"
has_encoder() { grep -qE "^ [VAS][.A-Z]{5} $1 " <<<"$encoders"; }

for req in libx264 aac; do
  if ! has_encoder "$req"; then
    echo "Error: required encoder $req not found in FFmpeg." >&2
    exit 1
  fi
done

echo "Generating auxiliary files in $media_dir..."

# Subtitle files (SRT and ASS)
cat > "$media_dir/en.srt" << 'SRT'
1
00:00:00,500 --> 00:00:02,500
English subtitle text
SRT

cat > "$media_dir/hr.ass" << 'ASS'
[Script Info]
Title: Croatian ASS subtitle
ScriptType: v4.00+
[V4+ Styles]
Format: Name, Fontname, Fontsize, PrimaryColour, SecondaryColour, OutlineColour, BackColour, Bold, Italic, Underline, StrikeOut, ScaleX, ScaleY, Spacing, Angle, BorderStyle, Outline, Shadow, Alignment, MarginL, MarginR, MarginV, Encoding
Style: Default,Arial,20,&H00FFFFFF,&H000000FF,&H00000000,&H00000000,0,0,0,0,100,100,0,0,1,1,1,2,10,10,10,1
[Events]
Format: Layer, Start, End, Style, Name, MarginL, MarginR, MarginV, Effect, Text
Dialogue: 0,0:00:00.50,0:00:02.50,Default,,0,0,0,,Hrvatski podnaslov
ASS

# Chapters metadata
cat > "$media_dir/chapters.ffmeta" << 'META'
;FFMETADATA1
title=Chapter Test
[CHAPTER]
TIMEBASE=1/1000
START=0
END=1000
title=Chapter 1 - Intro
[CHAPTER]
TIMEBASE=1/1000
START=1000
END=2000
title=Chapter 2 - Middle
[CHAPTER]
TIMEBASE=1/1000
START=2000
END=3000
title=Chapter 3 - Outro
META

# Cover image for MP3 attached picture
"$ffmpeg" -hide_banner -loglevel error -y -f lavfi -i "color=c=blue:s=120x120:d=1" -frames:v 1 "$media_dir/cover.jpg"

echo "Generating synthetic media files..."

# 1. H.264 + AAC in MP4
if [[ ! -f "$media_dir/h264_aac.mp4" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest "$media_dir/h264_aac.mp4"
fi

# 2. H.264 + AAC in MKV
if [[ ! -f "$media_dir/h264_aac.mkv" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest "$media_dir/h264_aac.mkv"
fi

# 3. HEVC in MKV
if [[ ! -f "$media_dir/hevc_aac.mkv" || $force -eq 1 ]]; then
  if has_encoder "libx265"; then
    "$ffmpeg" -hide_banner -loglevel error -y \
      -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
      -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
      -c:v libx265 -pix_fmt yuv420p -preset ultrafast -x265-params log-level=error \
      -c:a aac -b:a 64k -shortest "$media_dir/hevc_aac.mkv"
  else
    echo "Warning: libx265 encoder not found; skipping hevc_aac.mkv" >&2
  fi
fi

# 4. Two audio tracks with languages and one marked default
if [[ ! -f "$media_dir/two_audio_tracks.mkv" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -f lavfi -i "sine=frequency=880:sample_rate=48000:duration=3" \
    -map 0:v -map 1:a -map 2:a \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k \
    -metadata:s:a:0 language=eng -metadata:s:a:0 title="English" \
    -metadata:s:a:1 language=hrv -metadata:s:a:1 title="Hrvatski" \
    -disposition:a:0 default -disposition:a:1 0 \
    -shortest "$media_dir/two_audio_tracks.mkv"
fi

# 5. Embedded SRT and ASS subtitle tracks
if [[ ! -f "$media_dir/subtitles_srt_ass.mkv" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -i "$media_dir/en.srt" -i "$media_dir/hr.ass" \
    -map 0:v -map 1:a -map 2:0 -map 3:0 \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k \
    -c:s:0 srt -c:s:1 ass \
    -metadata:s:s:0 language=eng -metadata:s:s:0 title="English SRT" \
    -metadata:s:s:1 language=hrv -metadata:s:s:1 title="Hrvatski ASS" \
    -shortest "$media_dir/subtitles_srt_ass.mkv"
fi

# 6. Chapters in MKV
if [[ ! -f "$media_dir/chapters.mkv" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -i "$media_dir/chapters.ffmeta" \
    -map 0:v -map 1:a -map_metadata 2 -map_chapters 2 \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest "$media_dir/chapters.mkv"
fi

# 7. Video with no audio
if [[ ! -f "$media_dir/video_no_audio.mp4" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -an "$media_dir/video_no_audio.mp4"
fi

# 8. Audio-only FLAC
if [[ ! -f "$media_dir/audio_only.flac" || $force -eq 1 ]]; then
  if has_encoder "flac"; then
    "$ffmpeg" -hide_banner -loglevel error -y \
      -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
      -c:a flac -metadata title="Sine 440Hz" -metadata artist="Stratos Test" "$media_dir/audio_only.flac"
  else
    echo "Warning: flac encoder not found; skipping audio_only.flac" >&2
  fi
fi

# 9. Audio-only MP3 with cover art
if [[ ! -f "$media_dir/audio_mp3_cover.mp3" || $force -eq 1 ]]; then
  if has_encoder "libmp3lame"; then
    "$ffmpeg" -hide_banner -loglevel error -y \
      -f lavfi -i "sine=frequency=440:sample_rate=44100:duration=3" \
      -i "$media_dir/cover.jpg" \
      -map 0:a -map 1:v \
      -c:a libmp3lame -b:a 128k \
      -c:v mjpeg \
      -metadata:s:v title="Album cover" -metadata:s:v comment="Cover (front)" \
      -disposition:v attached_pic -id3v2_version 3 \
      -metadata title="MP3 with Cover" -metadata artist="Stratos Test" \
      "$media_dir/audio_mp3_cover.mp3"
  else
    echo "Warning: libmp3lame encoder not found; skipping audio_mp3_cover.mp3" >&2
  fi
fi

# 10. Rotation metadata (90 degrees display matrix)
if [[ ! -f "$media_dir/rotation_90.mp4" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast -c:a aac -b:a 64k -shortest "$media_dir/temp_rot.mp4"
  "$ffmpeg" -hide_banner -loglevel error -y \
    -display_rotation:v:0 90 -i "$media_dir/temp_rot.mp4" -c copy "$media_dir/rotation_90.mp4"
  rm -f "$media_dir/temp_rot.mp4"
fi

# 11. Interlaced video
if [[ ! -f "$media_dir/interlaced.mkv" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=25:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -flags +ildct+ilme -top 1 \
    -c:a aac -b:a 64k -shortest "$media_dir/interlaced.mkv"
fi

# 12. Odd frame rate 23.976 fps
if [[ ! -f "$media_dir/fps_23_976.mkv" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=24000/1001:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest "$media_dir/fps_23_976.mkv"
fi

# 13. Odd frame rate 29.97 fps
if [[ ! -f "$media_dir/fps_29_97.mkv" || $force -eq 1 ]]; then
  "$ffmpeg" -hide_banner -loglevel error -y \
    -f lavfi -i "testsrc2=size=320x180:rate=30000/1001:duration=3" \
    -f lavfi -i "sine=frequency=440:sample_rate=48000:duration=3" \
    -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
    -c:a aac -b:a 64k -shortest "$media_dir/fps_29_97.mkv"
fi

# 14. Truncated MKV (deliberately cut at 15 KB to test premature end / recovery)
if [[ ! -f "$media_dir/truncated.mkv" || $force -eq 1 ]]; then
  head -c 15000 "$media_dir/chapters.mkv" > "$media_dir/truncated.mkv"
fi

echo "Verifying file sizes (< 1 MB)..."
max_bytes=1048576
for media_path in "$media_dir"/*.mkv "$media_dir"/*.mp4 "$media_dir"/*.flac "$media_dir"/*.mp3; do
  [[ -f "$media_path" ]] || continue
  size=$(stat -c%s "$media_path" 2>/dev/null || stat -f%z "$media_path")
  base="$(basename "$media_path")"
  if [[ "$size" -ge "$max_bytes" ]]; then
    echo "Error: $base is $size bytes (exceeds 1 MB limit)." >&2
    exit 1
  fi
  printf '  %-26s %6d bytes (OK)\n' "$base" "$size"
done

echo "Generating ffprobe JSON fixtures into $fixtures_dir..."
for media_path in "$media_dir"/*.mkv "$media_dir"/*.mp4 "$media_dir"/*.flac "$media_dir"/*.mp3; do
  [[ -f "$media_path" ]] || continue
  base="$(basename "$media_path")"
  json_target="$fixtures_dir/$base.ffprobe.json"
  
  # Run ffprobe from inside the directory so format.filename is just the relative filename
  (
    cd "$media_dir"
    "$ffprobe" -v error -print_format json -show_format -show_streams -show_chapters "$base" > "$json_target"
  )
  echo "  wrote $base.ffprobe.json"
done

echo
echo "ffprobe fixtures generated successfully in $fixtures_dir."
