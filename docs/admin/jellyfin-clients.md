<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Using Jellyfin apps with Stratos

Stratos ships with a built-in plugin, the **Jellyfin-compatible API**, so that existing Jellyfin apps (on TVs,
phones, and so on) can use a Stratos server. It is on by default.

Per decision **D-45**, the Jellyfin-compatible API is supported throughout **Stratos v1 and v2**. Our own applications
(Stratos Media Player / SMP, Stratos TV Player / SMP-TV Web, and Stratos Server Manager / SSM) are the primary clients
published to app and TV stores. Any retirement of the compat API will only be evaluated in **v3 or later** with advance
notice under D-18.

Per decision **D-44**, Stratos will serve its own web client (the browser build of SMP-TV Web) at `/web`, not
jellyfin-web; client shells that load `/web` will get the Stratos web client. This is planned (card TVW-08) and not built yet.

> Today a Jellyfin app can find the server, sign in, browse films and series, and play a file: **as it is** (direct
> play, with seeking) when the app says it can, otherwise **converted** by the server (HLS: the video copied or
> transcoded to H.264, the audio to a codec the app takes; see [converting for devices](transcoding.md)). The app's
> quality setting (its bitrate limit) counts. Watch progress is saved: resume, Continue watching and Next up work
> (JFC-05, merged 2026-10-17). Favourites are not done yet; they wait for profiles. `COMPAT-ROUTES.md` in the plugin's
> source folder lists what is done.
>
> The decision comes from the `DeviceProfile` the app sends with `PlaybackInfo`; an app that sends none (or an empty
> one) gets direct play. The server needs FFmpeg for the conversion; without it such files do not play
> (`NoCompatibleStream`).

## Apps tried so far

Dates are when the result was recorded.
Anything without a date was **not rechecked** on 2026-10-21.

| App | Result |
|-----|--------|
| Jellyfin for Tizen 1.1.0 (a Samsung Tizen monitor and a Samsung TV) | With the address typed in, accepts the server and shows its sign-in form (first real client, 2026-10-11). The app cannot search the network: **not rechecked**. |
| Moonfin for Android 2.6.0 (a phone) | First sign-in, 2026-10-16. Browses and plays, direct play and converted (HLS) files with seeking, 2026-10-17. |
| Jellyfin's Android phone app | Finds the server, then fails with "cannot connect". **Not rechecked** since the test. The app loads Jellyfin's web client from the server; Stratos does not serve jellyfin-web, serving its own web client at `/web` instead (D-44). |
| Jellyfin for webOS (LG TV) | "Not usable" (the page's earlier result). **Not rechecked**: the webOS probe (`docs/qa/webos-probe.md`) has no recorded result in the development log. |
| Jellyfin for Android TV (Google TV) | Not tested yet. **Not rechecked** since then. |

## Known gaps

- **Subtitles and collections** (JFC-04.3, COLL-02 to COLL-04) were merged on 2026-10-18. **Not rechecked**
  whether an app has shown them since.
- **Favourites** are not stored yet (they wait for profiles). Checked: no favourite route exists in the compat code.
- **Quick Connect** is switched off: `/QuickConnect/Initiate` answers 401 with "Quick connect is disabled"
  (checked in the code). The earlier note that a phone's Quick Connect screen showed a raw 404 is **not rechecked**
  (no entry in the development log).
  Sign in with the user name and password.
- **Jellyfin's own Android phone app** cannot use Stratos (see the table above) because it loads Jellyfin's web client
  from the server; Stratos will serve its own web client at `/web` rather than jellyfin-web (D-44, planned). Our native Stratos Media
  Player (SMP) app covers Android phones.
- The results above come from tests on real devices. Anything not in the table has not been tried.

## Two ports

| Port | What answers there |
|------|--------------------|
| **8790** (`Stratos:HttpPort`) | Stratos's own API. Stratos apps use it (the web admin has its own admin port, D-37; `/web` comes later, D-44). |
| **8096** (`Plugins:jellyfin_compat:HttpPort`) | The Jellyfin-compatible API, and nothing else (supported through v2, D-45). Jellyfin apps use it. |

Neither port answers the other's requests (as stated in the server README; **not rechecked** on the running server
here). 8096 is the port Jellyfin itself uses, so its apps assume it when you type only a host name.

In a Jellyfin app, enter `http://<server address>:8096`. On the same network the app usually finds the server
by itself (it asks on UDP port 7359, and Stratos answers). A Samsung TV Jellyfin app cannot search the network
(**not rechecked**), so on a Samsung TV the address is typed.

## Settings

All under `Plugins:jellyfin_compat` (environment variables: `Plugins__jellyfin_compat__HttpPort`, …):

| Setting | Default | Meaning |
|---------|---------|---------|
| `Enabled` | `true` (default **not rechecked**) | `false` switches the plugin off: the port is not opened and no Jellyfin route exists. Takes effect at the next start. |
| `HttpPort` | `8096` | The port of the Jellyfin-compatible API. Change it when a Jellyfin server runs on the same machine. |
| `PublishedUrl` | none | The address apps are told to use, for example `https://media.example.org`. Set it when the server runs behind a reverse proxy or in a container with its own network. |
| `Discovery:Enabled` | `true` | Answer the discovery question of Jellyfin apps on the local network. Only senders on a local network are answered: private, link-local and loopback IPv4 addresses, `100.64.0.0/10` (Tailscale, carrier-grade NAT), and IPv6 loopback, link-local (`fe80::/10`) and unique-local (`fc00::/7`) addresses. |
| `Discovery:Port` | `7359` | The UDP port for discovery. Jellyfin apps only ask on 7359. |
| `ProductName` | `Jellyfin Server` | The product name in the system information. Some Jellyfin apps refuse a server that reports anything else, so leave it unless you know your apps accept another value. Your server's own name is not affected. |

If you configure the server's addresses yourself (`urls` or `Kestrel:Endpoints`), include an address with the
compat port, or the Jellyfin-compatible API is not reachable (as stated in the server source; **not rechecked** here).

## In a container

Publish both TCP ports. Discovery works only when the container shares the host's network (`--network host`),
because a broadcast does not pass a published port; without it, type the address into the app
(**not rechecked**).

## Which requests are still unanswered

A request for a Jellyfin route the plugin does not have yet is answered with 404 and written to the log as
`Unknown compat route`, with the app's name and version. That log line is in the code; that tokens are never
logged is **not rechecked** here.
