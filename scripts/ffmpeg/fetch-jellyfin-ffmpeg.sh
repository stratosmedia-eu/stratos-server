#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
# Downloads the pinned portable jellyfin-ffmpeg release for Linux (amd64/arm64) or macOS (x86_64/arm64),
# verifies its published SHA-256 digest from scripts/ffmpeg/version.txt, and unpacks ffmpeg and ffprobe
# into the target folder (default: src/sms/Stratos.MediaServer/ffmpeg).
# Usage: bash scripts/ffmpeg/fetch-jellyfin-ffmpeg.sh [target-dir]
set -euo pipefail

script_dir="$(cd "$(dirname "$0")" && pwd)"
repo_root="$(cd "$script_dir/../.." && pwd)"

# shellcheck source=scripts/ffmpeg/version.txt
source "$script_dir/version.txt"

target_dir="${1:-$repo_root/src/sms/Stratos.MediaServer/ffmpeg}"

os_name="$(uname -s)"
arch_name="$(uname -m)"

case "${os_name}:${arch_name}" in
  Linux:x86_64|Linux:amd64)
    asset_arch="linux64"
    expected_sha256="$SHA256_LINUX64"
    ;;
  Linux:aarch64|Linux:arm64)
    asset_arch="linuxarm64"
    expected_sha256="$SHA256_LINUXARM64"
    ;;
  Darwin:x86_64)
    asset_arch="mac64"
    expected_sha256="$SHA256_MAC64"
    ;;
  Darwin:arm64|Darwin:aarch64)
    asset_arch="macarm64"
    expected_sha256="$SHA256_MACARM64"
    ;;
  *)
    echo "error: unsupported OS/architecture for fetch-jellyfin-ffmpeg.sh: ${os_name} ${arch_name}" >&2
    exit 1
    ;;
esac

asset_name="jellyfin-ffmpeg_${JELLYFIN_FFMPEG_VERSION}_portable_${asset_arch}-gpl.tar.xz"
download_url="https://github.com/jellyfin/jellyfin-ffmpeg/releases/download/v${JELLYFIN_FFMPEG_VERSION}/${asset_name}"

mkdir -p "$target_dir"
tmp_archive="$(mktemp "$target_dir/.jellyfin-ffmpeg.XXXXXX.tar.xz")"
trap 'rm -f "$tmp_archive"' EXIT

echo "Downloading ${asset_name} from ${download_url} ..."
curl -fsSL -o "$tmp_archive" "$download_url"

if command -v sha256sum >/dev/null 2>&1; then
  actual_sha256="$(sha256sum "$tmp_archive" | awk '{print $1}')"
elif command -v shasum >/dev/null 2>&1; then
  actual_sha256="$(shasum -a 256 "$tmp_archive" | awk '{print $1}')"
else
  echo "error: neither sha256sum nor shasum is installed to verify the download" >&2
  exit 1
fi

if [ "$actual_sha256" != "$expected_sha256" ]; then
  echo "error: SHA-256 checksum mismatch for ${asset_name}!" >&2
  echo "  expected: ${expected_sha256}" >&2
  echo "  actual:   ${actual_sha256}" >&2
  exit 1
fi

echo "SHA-256 verified (${actual_sha256}). Unpacking into ${target_dir} ..."
tar -xf "$tmp_archive" -C "$target_dir"
chmod 755 "$target_dir/ffmpeg" "$target_dir/ffprobe"
if [ "$os_name" = "Darwin" ] && command -v xattr >/dev/null 2>&1; then
  xattr -rd com.apple.quarantine "$target_dir/ffmpeg" "$target_dir/ffprobe" 2>/dev/null || true
fi

echo "Installed jellyfin-ffmpeg ${JELLYFIN_FFMPEG_VERSION} into ${target_dir}"
