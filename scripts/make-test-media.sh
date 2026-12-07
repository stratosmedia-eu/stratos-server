#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
#
# QA-01: generates a small set of synthetic media files with FFmpeg (a few seconds each, 320x180).
# No real media: picture is lavfi testsrc2, audio is sine tones, text is made up here.
# A codec the local FFmpeg cannot encode is skipped with a note, not an error.
#
# Usage: scripts/make-test-media.sh [--force] [output-dir]
#   output-dir   default: test-media/ in the repository root (git-ignored)
#   --force      regenerate files that already exist
# FFmpeg is taken from $STRATOS_FFMPEG_PATH (a directory or the executable), else the PATH.
set -euo pipefail

force=0
out=""
for arg in "$@"; do
  case "$arg" in
    --force) force=1 ;;
    -h|--help) sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'; exit 0 ;;
    *) out="$arg" ;;
  esac
done

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
out="${out:-$root/test-media}"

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
command -v "$ffprobe" >/dev/null || { echo "ffprobe not found next to FFmpeg." >&2; exit 1; }

mkdir -p "$out"
encoders="$("$ffmpeg" -hide_banner -encoders 2>/dev/null)"
has_encoder() { grep -qE "^ [VAS][.A-Z]{5} $1 " <<<"$encoders"; }

# Source streams: 3 seconds of picture, and tones with different pitches per track.
vsrc=(-f lavfi -i "testsrc2=size=320x180:rate=15:duration=3")
asrc() { echo -f lavfi -i "sine=frequency=$1:sample_rate=48000:duration=3"; }

made=0
skipped=0
# make <file> <needed-encoder|-> <ffmpeg arguments...>
make() {
  local file="$1" needs="$2"; shift 2
  if [[ "$needs" != "-" ]] && ! has_encoder "$needs"; then
    echo "skip   $file (this FFmpeg has no $needs)"; skipped=$((skipped + 1)); return 0
  fi
  if [[ -f "$out/$file" && $force -eq 0 ]]; then
    echo "have   $file"; return 0
  fi
  local log
  if log="$("$ffmpeg" -hide_banner -loglevel error -y "$@" "$out/$file" 2>&1)"; then
    echo "made   $file"; made=$((made + 1))
  else
    rm -f "$out/$file"
    echo "skip   $file (FFmpeg could not make it with this build)"; skipped=$((skipped + 1))
    tail -n 3 <<<"$log" | sed 's/^/         /'
  fi
}

# Text subtitles and chapters are written here, next to the media, so every run is self-contained.
cat >"$out/en.srt" <<'SRT'
1
00:00:00,200 --> 00:00:01,200
First line of the English subtitle.

2
00:00:01,500 --> 00:00:02,800
Second line.
SRT
cat >"$out/hr.srt" <<'SRT'
1
00:00:00,200 --> 00:00:01,200
Prva linija hrvatskih titlova.

2
00:00:01,500 --> 00:00:02,800
Druga linija.
SRT
cat >"$out/chapters.ffmeta" <<'META'
;FFMETADATA1
title=Stratos test book
artist=Test Narrator
[CHAPTER]
TIMEBASE=1/1000
START=0
END=1000
title=Chapter 1
[CHAPTER]
TIMEBASE=1/1000
START=1000
END=2000
title=Chapter 2
[CHAPTER]
TIMEBASE=1/1000
START=2000
END=3000
title=Chapter 3
META

h264=libx264
hevc=libx265
# AV1: first encoder this build has.
av1=""
for candidate in libsvtav1 libaom-av1 librav1e; do
  if has_encoder "$candidate"; then av1="$candidate"; break; fi
done

aac=(-c:a aac -b:a 64k)

# --- Video: codec x bit depth ------------------------------------------------------------------
make h264_8bit.mp4  "$h264" "${vsrc[@]}" $(asrc 440) -c:v libx264 -pix_fmt yuv420p -preset ultrafast "${aac[@]}" -shortest
make h264_10bit.mkv "$h264" "${vsrc[@]}" $(asrc 440) -c:v libx264 -pix_fmt yuv420p10le -preset ultrafast "${aac[@]}" -shortest
make hevc_8bit.mkv  "$hevc" "${vsrc[@]}" $(asrc 440) -c:v libx265 -pix_fmt yuv420p -preset ultrafast -x265-params log-level=error "${aac[@]}" -shortest
make hevc_10bit.mkv "$hevc" "${vsrc[@]}" $(asrc 440) -c:v libx265 -pix_fmt yuv420p10le -preset ultrafast -x265-params log-level=error "${aac[@]}" -shortest
if [[ -n "$av1" ]]; then
  case "$av1" in
    libsvtav1)  av1opts=(-preset 12) ;;
    libaom-av1) av1opts=(-cpu-used 8 -row-mt 1) ;;
    *)          av1opts=(-speed 10) ;;
  esac
  make av1_8bit.mkv  "$av1" "${vsrc[@]}" $(asrc 440) -c:v "$av1" -pix_fmt yuv420p "${av1opts[@]}" "${aac[@]}" -shortest
  make av1_10bit.mkv "$av1" "${vsrc[@]}" $(asrc 440) -c:v "$av1" -pix_fmt yuv420p10le "${av1opts[@]}" "${aac[@]}" -shortest
else
  echo "skip   av1_8bit.mkv, av1_10bit.mkv (this FFmpeg has no AV1 encoder)"; skipped=$((skipped + 2))
fi

# --- HDR flags: colour metadata that players and probes read (HDR10 with mastering data, HLG) ----
make hevc_hdr10.mkv "$hevc" "${vsrc[@]}" -c:v libx265 -pix_fmt yuv420p10le -preset ultrafast \
  -color_primaries bt2020 -color_trc smpte2084 -colorspace bt2020nc \
  -x265-params "log-level=error:hdr10=1:repeat-headers=1:colorprim=bt2020:transfer=smpte2084:colormatrix=bt2020nc:master-display=G(13250,34500)B(7500,3000)R(34000,16000)WP(15635,16450)L(10000000,1):max-cll=1000,400" -an
make hevc_hlg.mkv   "$hevc" "${vsrc[@]}" -c:v libx265 -pix_fmt yuv420p10le -preset ultrafast \
  -color_primaries bt2020 -color_trc arib-std-b67 -colorspace bt2020nc \
  -x265-params "log-level=error:colorprim=bt2020:transfer=arib-std-b67:colormatrix=bt2020nc" -an

# --- Audio: three tracks with languages, one 5.1, the second one default -------------------------
make multi_audio.mkv "$h264" "${vsrc[@]}" $(asrc 220) $(asrc 440) $(asrc 880) \
  -map 0:v -map 1:a -map 2:a -map 3:a \
  -c:v libx264 -pix_fmt yuv420p -preset ultrafast \
  -c:a aac -b:a 64k -ac:a:0 2 -ac:a:1 6 -ac:a:2 2 \
  -metadata:s:a:0 language=eng -metadata:s:a:0 title="English stereo" \
  -metadata:s:a:1 language=deu -metadata:s:a:1 title="Deutsch 5.1" \
  -metadata:s:a:2 language=hrv -metadata:s:a:2 title="Hrvatski" \
  -disposition:a:0 0 -disposition:a:1 default -shortest

# --- Text subtitles: SRT in Matroska (two languages, one forced), mov_text in MP4 ---------------
make subtitles_text.mkv "$h264" "${vsrc[@]}" $(asrc 440) -i "$out/en.srt" -i "$out/hr.srt" \
  -map 0:v -map 1:a -map 2:0 -map 3:0 \
  -c:v libx264 -pix_fmt yuv420p -preset ultrafast "${aac[@]}" -c:s srt \
  -metadata:s:s:0 language=eng -metadata:s:s:1 language=hrv -disposition:s:1 forced -shortest
make subtitles_mov_text.mp4 "$h264" "${vsrc[@]}" $(asrc 440) -i "$out/en.srt" \
  -map 0:v -map 1:a -map 2:0 \
  -c:v libx264 -pix_fmt yuv420p -preset ultrafast "${aac[@]}" -c:s mov_text \
  -metadata:s:s:0 language=eng -shortest

# --- Chapters: video in Matroska, audiobook in M4B ------------------------------------------------
make chapters.mkv "$h264" "${vsrc[@]}" $(asrc 440) -i "$out/chapters.ffmeta" \
  -map 0:v -map 1:a -map_metadata 2 -map_chapters 2 \
  -c:v libx264 -pix_fmt yuv420p -preset ultrafast "${aac[@]}" -shortest
make audiobook_chapters.m4b - $(asrc 330) -i "$out/chapters.ffmeta" \
  -map 0:a -map_metadata 1 -map_chapters 1 -c:a aac -b:a 48k -f ipod

echo
echo "$made made, $skipped skipped. Folder: $out"
echo "Streams per file:"
for file in "$out"/*.mkv "$out"/*.mp4 "$out"/*.m4b; do
  [[ -f "$file" ]] || continue
  printf '  %-26s %s\n' "$(basename "$file")" \
    "$("$ffprobe" -v error -show_entries stream=codec_name,pix_fmt -of csv=p=0:s=/ "$file" | paste -sd' ' -)"
done
