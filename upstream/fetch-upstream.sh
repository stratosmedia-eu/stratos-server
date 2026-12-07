#!/usr/bin/env bash
# Downloads the reference upstream sources at the exact commits recorded in upstream/README.md.
# Checkouts are git-ignored; only this script and README.md are tracked.
# Usage (from anywhere): bash upstream/fetch-upstream.sh
# Windows PowerShell: & "C:\Program Files\Git\bin\bash.exe" upstream/fetch-upstream.sh
set -euo pipefail
cd "$(dirname "$0")"

# fetch <folder> <url> <commit>
fetch() {
  local name=$1 url=$2 commit=$3
  if [ -d "$name/.git" ]; then
    echo "skip  $name (already present)"
    return
  fi
  git init -q "$name"
  git -C "$name" remote add origin "$url"
  git -C "$name" fetch -q --depth 1 origin "$commit"
  git -C "$name" checkout -q FETCH_HEAD
  echo "ok    $name @ ${commit:0:12}"
}

fetch jellyfin https://github.com/jellyfin/jellyfin.git 83d0d0e7f76e23e2e085c8ff67d28b772d35967d
fetch intro-skipper https://github.com/Intro-Skipper/intro-skipper.git 36146503c2101973075ff48b9c5ac577de32873b
fetch jellyfin-plugin-opensubtitles https://github.com/jellyfin/jellyfin-plugin-opensubtitles.git 60d2c74d4e8bbee738fa88288fa5c583036c4183
fetch jellyfin-plugin-bookshelf https://github.com/jellyfin/jellyfin-plugin-bookshelf.git a94213af2262196f019332faacd483f443e2c360
fetch audiobookshelf https://github.com/advplyr/audiobookshelf.git 3563d49424d50170324de9236a24c591b6d965e9
fetch jellyscrub https://github.com/nicknsy/jellyscrub.git 8e43d5a117b686a10136014e03c6dccb4f3c9970
# Client references (D-01: clients are GPL-3.0)
fetch plezy https://github.com/edde746/plezy.git 65b4c2d3e8c81b82b7b38651f29a6af1b4c41559
fetch findroid https://github.com/jarnedemeulemeester/findroid.git 1b48de9216bbd15867383cfd66ecea97bcd29de3
# jellyfin-androidtv is GPL-2.0: ideas only, never copy or port its code.
fetch jellyfin-androidtv https://github.com/jellyfin/jellyfin-androidtv.git 09c912d39226d881d657400432af6e9c26377df3
# TV / web references
fetch jellyfin-web https://github.com/jellyfin/jellyfin-web.git fb9fff44b0c1280d44c8364577383d47e40c7bc2
fetch jellyfin-tizen https://github.com/jellyfin/jellyfin-tizen.git 31408c121e34e73c9f50c4e201c05e95140675df
fetch jellyfin-webos https://github.com/jellyfin/jellyfin-webos.git ab4794046467cdb88212ccc29212300cf9112a43
# Later-phase references (comics/ebooks, Apple, Trakt, Roku)
fetch kavita https://github.com/Kareadita/Kavita.git f75863cb77c0f6aa26e0794a1848294e63c9d07d
fetch silo-server https://github.com/Silo-Server/silo-server.git 3bc9e58c51970f261d41848ff411713894d53243
fetch komga https://github.com/gotson/komga.git 519e352aa894b2fdc80660f1dde21b98cf328e3e
fetch swiftfin https://github.com/jellyfin/Swiftfin.git 7d778734a9dce3e37b593c3c54f4dfb5a140e28b
fetch jellyfin-plugin-trakt https://github.com/jellyfin/jellyfin-plugin-trakt.git fee748471e114df17bdc44fc4e010e0c7ec85d69
# Multi-server federation (D-14, FED epic): MIT
fetch JellyfinFederationPlugin https://github.com/Angablade/JellyfinFederationPlugin.git 8cc94f898da5f246719fb69d9c6de1d61e4489ab
# jellyfin-roku is GPL-2.0: ideas only, never copy or port its code.
fetch jellyfin-roku https://github.com/jellyfin/jellyfin-roku.git 72cfe985d4567e40f98dc098490a73eb141de85a
# Moonfin (D-59: our client is a hard fork of Moonfin-Core; these stay as references to follow what is new)
fetch moonfin-core https://github.com/Moonfin-Client/Moonfin-Core.git b315be2b1e22d627791f24450c0fd75b06cee5e3
fetch moonfin-smarttv https://github.com/Moonfin-Client/Smart-TV.git d079dd8cb36412401963f6101bb9089479d844b5
fetch moonfin-plugin https://github.com/Moonfin-Client/Plugin.git afb2e7356ebc6756d6fc730905ff0895c3c84ceb
# Moonfin Themes and Roku are GPL-2.0 (no "or later"): ideas only, never copy or port their code.
fetch moonfin-themes https://github.com/Moonfin-Client/Themes.git 2fc6822b5fe1f0b2c07f5b3952c7bb0d3b6481f6
fetch moonfin-roku https://github.com/Moonfin-Client/Roku.git 7639addab7adcc70294d197a3a3f922cb67a38b1
# JellyFlix is intentionally NOT fetched: it has no license, so nothing from it may be reused.
