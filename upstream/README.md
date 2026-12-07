# upstream/: reference sources

Shallow checkouts of the projects Stratos learns from or adapts code from. **Never edit them, never
reference or compile them.** The checkouts are git-ignored; this file and `fetch-upstream.sh` are tracked.
In a fresh clone or a cloud session, run `bash upstream/fetch-upstream.sh` first.

| Folder | Source | Commit | License | Use |
|--------|--------|--------|---------|-----|
| `jellyfin` | github.com/jellyfin/jellyfin | `83d0d0e` | GPLv2 repo LICENSE; key packages declare GPL-3.0-only | Adapt into **SMS only** (server code), with provenance |
| `intro-skipper` | github.com/Intro-Skipper/intro-skipper | `36146503c210` | GPL-3.0 | Adapt into SMS only |
| `jellyfin-plugin-opensubtitles` | github.com/jellyfin/jellyfin-plugin-opensubtitles | `60d2c74` | GPL-3.0 | Adapt into SMS only |
| `jellyfin-plugin-bookshelf` | github.com/jellyfin/jellyfin-plugin-bookshelf | `a94213a` | MIT | Adapt anywhere, keeping the MIT notice |
| `audiobookshelf` | github.com/advplyr/audiobookshelf | `3563d49` | GPL-3.0 (JavaScript) | Ideas, or translated logic into SMS only |
| `jellyscrub` | github.com/nicknsy/jellyscrub | `8e43d5a` | MIT | Reference (obsolete since Jellyfin 10.9 has trickplay built in) |
| `plezy` | github.com/edde746/plezy | `65b4c2d` | GPL-3.0 (Dart/Flutter) | **Clients only** (D-01): UI structure and client logic may be ported to C#/TypeScript, with provenance. Has TV focus handling, mpv integration, Watch Together, downloads. Never copy its name, logo, or artwork. |
| `findroid` | github.com/jarnedemeulemeester/findroid | `1b48de9` | GPL-3.0 (Kotlin) | **Clients only**: Media3/ExoPlayer and mpv usage on Android, with provenance |
| `jellyfin-androidtv` | github.com/jellyfin/jellyfin-androidtv | `09c912d` | **GPL-2.0** (no "or later" found) | **Read for ideas only. Do not copy or port code**: GPL-2.0-only is incompatible with our GPL-3.0 |
| `jellyfin-web` | github.com/jellyfin/jellyfin-web | `fb9fff4` | GPL-2.0-or-later (per `package.json`; LICENSE file is GPLv2) | Clients and SMS, with provenance ("or later" lets us take it under GPL-3.0). Most useful: `src/scripts/browserDeviceProfile.js` (what Tizen, webOS, and browsers can play) for STR-02 device profiles and TV Web. **Not** a base for our TV app (D-02). |
| `jellyfin-tizen` | github.com/jellyfin/jellyfin-tizen | `31408c1` | MPL-2.0 | Clients: Tizen packaging, `config.xml`, key handling (keep the MPL notice on files taken from it) |
| `jellyfin-webos` | github.com/jellyfin/jellyfin-webos | `ab47940` | MPL-2.0 | Clients: webOS packaging, `appinfo.json`, launch handling (keep the MPL notice) |
| `kavita` | github.com/Kareadita/Kavita | `f75863c` | GPL-3.0 (C#) | SMS (CMX, EBK): comic and ebook parsing, ComicInfo, reading progress; with provenance |
| `silo-server` | github.com/Silo-Server/silo-server | `3bc9e58` | AGPL-3.0-or-later (Go; LICENSE is the AGPL v3 text, README says "or later", SILO-R1) | **SMS only**(take ideas, and port code where it helps): a port from Go to C# is derived work and needs provenance; AGPL-3.0-or-later code may go into our AGPL-3.0-only server; **not into the clients** (GPL-3.0-only) |
| `komga` | github.com/gotson/komga | `519e352` | MIT (Kotlin) | Anywhere, keeping the MIT notice: series/volume handling ideas for CMX |
| `swiftfin` | github.com/jellyfin/Swiftfin | `7d77873` | MPL-2.0 (Swift) | Apple clients later (ATV, SMP-MOB-02); keep the MPL notice on files taken from it |
| `jellyfin-plugin-trakt` | github.com/jellyfin/jellyfin-plugin-trakt | `fee7484` | MIT | TRKT plugin, keeping the MIT notice |
| `JellyfinFederationPlugin` | github.com/Angablade/JellyfinFederationPlugin | `8cc94f8` | MIT (C#) | Multi-server federation (FED, D-14): ideas, or adapted code keeping the MIT notice |
| `moonfin-core` | github.com/Moonfin-Client/Moonfin-Core | `b315be2` | GPL-3.0 (README: "or later"; Dart/Flutter) | **Clients** (D-59): the base of our hard fork; this checkout is the reference to follow what upstream adds (SPK-06). Never use the name "Moonfin" or its logos in our apps |
| `moonfin-smarttv` | github.com/Moonfin-Client/Smart-TV | `d079dd8` | MPL-2.0 (JS, Enact; check per file, some parts Apache-2.0, images from jellyfin-ux) | **Clients**: per-file copies keep MPL-2.0 and get provenance (webOS player, Tizen profiles, subtitle stack) |
| `moonfin-plugin` | github.com/Moonfin-Client/Plugin | `afb2e73` | GPL-3.0 (C#, "Moonbase" Jellyfin plugin) | **SMS** (server features Moonfin expects: settings sync, requests, push), adapted with provenance; a GPL-3.0-only file keeps its header |
| `moonfin-themes` | github.com/Moonfin-Client/Themes | `2fc6822` | GPL-2.0 (no "or later") | Ideas only (theme catalogue format); never copy |
| `moonfin-roku` | github.com/Moonfin-Client/Roku | `7639add` | GPL-2.0-only (jellyfin-roku fork) | **Clients** (D-59, owner 2026-11-22 and 2026-11-25: every Moonfin player is ours): the base of our Roku fork, which stays a separate GPL-2.0-only program; no GPL-3.0 code goes into it |
| `jellyfin-roku` | github.com/jellyfin/jellyfin-roku | `72cfe98` | **GPL-2.0** (no "or later" found) | **Read for ideas only. Do not copy or port code** (ROKU) |
| ~~`JellyFlix`~~ | github.com/prayag17/JellyFlix | n/a | **none** | **Do not use.** Not fetched; the old checkout was deleted 2026-10-10. |

Every file adapted into `src/` gets an entry in the root `UPSTREAM.md` (provenance list).

**Weekly check (Mondays):** `bash upstream/check-upstream.sh` lists the sources that moved past their pin and every
file in `UPSTREAM.md` that changed upstream since its recorded commit (jellyfin against its latest release). It
changes nothing; a changed adapted file gets a GAPS row so its change is reviewed for porting.

