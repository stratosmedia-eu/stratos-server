<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Admin access: ports, firewall, reverse proxy, VPN

> The media-access page ([Reaching Stratos from outside](reverse-proxy.md)) is the guide for remote playback;
> this page is about administration.

Server administration (libraries, accounts, plugins, settings, audit, jobs) is kept off the port
that family members and friends use to watch. This page explains where admin lives, how to reach
it from home and from outside, and why remote admin needs three locks.

## 1. Two ports, two jobs

| Port | Who uses it | What is on it | Can a router forward reach it? |
|---|---|---|---|
| **Media port** (8790 by default) | Everyone who watches: apps, profiles, playback, progress, their own settings and password | Browsing, playback, progress, sign-in | Yes. This is the only port you forward to the internet, if you need remote watching |
| **Admin port** (8791 by default) | Server admins only, from the home network or a VPN | Libraries, roots, accounts, invites, plugins, server settings, audit, jobs, the Server Manager web page | No. It binds only to private addresses, and a forward cannot point at it |

Because the admin port is separate, a router forward for watching cannot expose administration. This
is by design (D-37).

Change the port with `Stratos:Admin:HttpPort` in the server's JSON config file, or the environment variable
`Stratos__Admin__HttpPort`. It must differ from the media port. In Docker, publish the admin port only to your LAN
(for example `192.168.1.20:8791:8791`), never `8791:8791` on all addresses.

## 2. The admin port binds to private addresses only

- By default the admin port listens on loopback and the private addresses of the server's network interfaces
  (your home LAN), found at start-up. It never listens on all interfaces. To choose the addresses yourself, set
  `Stratos:Admin:BindAddresses` (a list of home-network addresses, never a wildcard or an internet address).
- A VPN in the shared range `100.64.0.0/10` (Tailscale and similar) does **not** count as the home network on the
  admin port by default, because such an address can also belong to a stranger behind the provider's NAT. If you
  use Tailscale for admin, set `Stratos:Admin:TrustCgnatVpn` to `true` in the config file or environment.
- A request that arrives on the admin port from outside the home network gets **404 Not Found**,
  not 403. A 404 shows nothing about whether an admin API exists.
- Trusted proxies are respected: if you put the server behind a reverse proxy, see section 4.

## 3. Firewall

- Forward **only** the media port (if you forward at all). Do not forward the admin port, or the
  web page's port, from the router.
- On the server's own firewall, allow the admin port only from your LAN or VPN subnet.
- A quick self-check: from outside your network (a phone on mobile data), the admin port must not
  answer at all. From a laptop on your home Wi-Fi, the admin page must load.

## 4. Reverse proxy

- A reverse proxy in front of the **media port** is fine: it is the same setup as
  [Reaching Stratos from outside](reverse-proxy.md).
- Do **not** put the admin port behind a public reverse proxy. If you need admin away from home,
  use a VPN (section 6), not a proxy on the internet.
- The server must be told which proxy address to trust, or every request looks like it comes from
  the proxy (`Stratos:Network:TrustedProxies`).
- **Header-less forwarders make every caller look local.** A Docker userland proxy, `ssh -R` or `socat` in front of the
  admin port passes no client address, so a stranger would look like a home caller. Do not forward the admin port
  with these. In a container, Stratos writes a warning about this to its log at every start, because it cannot tell
  such a forwarder from a home caller by itself.

## 5. The three locks for remote administration

Administering the server from outside the home network is **hard to switch on, on purpose**. All
three locks must be open:

1. **A setting in the server's JSON config file** on the server's own disk: `Stratos:Admin:AllowRemote` set to
   `true` (in `appsettings*.json`, or the environment variable `Stratos__Admin__AllowRemote`). The admin API and the
   apps can never change this setting.
2. **The switch in the admin app**, off by default (the server setting `admin.remote`), which only an admin on the
   home network can turn on.
3. **Two-factor sign-in (2FA)** on the admin account (D-34): an authenticator app code at every
   sign-in to the admin account.

Every remote admin sign-in is written to the audit trail (D-33), and so is a refused attempt of someone who is
signed in (an attempt without a sign-in is not, so scanners cannot fill the trail). If any of the three locks is
closed, the admin port answers 404 to a caller outside the home network, also for the admin app's files at `/admin`
(they load from outside only while the first two locks are open). A remote admin session is short: the second
factor is part of the access token of that sign-in only, not of the tokens a refresh or a profile switch gives, so
it ends with that token (15 minutes) and the next remote session needs a new sign-in with a code. Until two-factor
sign-in ships, remote admin stays off whatever the first two locks say.

From outside the home network a server admin is an ordinary profile everywhere else too: the Jellyfin-compatible
port gives them only their own user and no system information, and the live updates of the media port leave out
the administration events (jobs, offline storage).

## 6. Remote admin through a VPN (the recommended way)

1. Install WireGuard or Tailscale on the server and on the device you admin from.
2. Give the server its VPN address and add it to `Stratos:Admin:BindAddresses`. For Tailscale, also set
   `Stratos:Admin:TrustCgnatVpn` (section 2).
3. Connect the device to the VPN and open the Server Manager, or the web page on the VPN address.
4. Apply the three locks in section 5 first.

A WireGuard address in a private range counts as a LAN address. A Tailscale address counts only with
`TrustCgnatVpn`.

## 7. Checklist before you trust it

- [ ] The media port is the only forwarded port (or none, if you do not watch remotely).
- [ ] The admin port answers from your LAN and from your VPN, and not from mobile data.
- [ ] The built-in web admin (`/admin`) is only for the first run: after setup it switches itself off. A web admin
      in its own container, or the Server Manager app, does the rest. (`Stratos:Admin:WebAppEnabled` keeps it on, on
      the admin port only.)
- [ ] Remote admin is off unless you have turned on all three locks.
- [ ] 2FA is on for the admin account.

## 8. In the Server Manager

*Planned (not built yet):* away from home, the Server Manager's admin screens will say "Available on your home network" instead of failing. Media playback already keeps working everywhere.

## 9. The web admin has no well-known address, and scanners are trapped (SEC-08)

### Choosing the admin path at setup and in Server Manager

The web admin has no fixed public address. When setting up Stratos for the first time, the setup wizard asks you to choose your own admin path:

- **Rules:** The path must be at least 6 characters long and contain only ASCII letters, digits, and dashes (for example, `/my-control-deck-42`). It must be a single path segment without slashes.
- **Refused names:** Common, predictable names are refused: `admin`, `administrator`, `manage`, `manager`, `dashboard`, `setup`, `login`, `panel`, `control`, `console`, `wp-admin`, `cpanel`, `system`, `settings`, and any names listed in `Stratos:Admin:RefusedPaths`. In addition, any name matching an existing server route (such as `videos` or `sessions`) is refused.
- **Changing the path:** You can change your chosen path later in the Server Manager settings or via the admin API (`PUT /api/v1/system/admin-path`). The change is written to the audit trail.

### What `/admin` does before and after

- **Before setup finishes:** While initial setup is open, the setup wizard is served at `/admin` on the admin port.
- **After setup finishes:** Once setup is complete, `/admin` and all other unassigned paths return a plain `404 Not Found` response without any server identification headers. Only your chosen path serves the Server Manager web app, and only on the admin port from the home network.
- **Existing installs:** A server set up before this feature existed, or initialized by a client that does not yet prompt for a path, keeps serving the web admin at `/admin` until an admin chooses a custom path.

### Scanner traps

Automated internet scanners look for common web software paths. Stratos quietly traps them:

- **Trapping probe paths:** A request from outside the home network for a probe path (`/.env`, `/wp-login.php`, `/.git`, `/phpmyadmin`, `/vendor/phpunit`, and others configured in `Stratos:Security:Scanners:ProbePaths`) is held for `TarpitSeconds` (default 3 seconds, with at most 32 requests held at once). It then receives a plain `404 Not Found`, and the caller is added to the block list.
- **Sign-in rate limits:** A caller from outside the home network who exceeds the sign-in rate limit is also added to the block list for `SignInBlockMinutes` (default 60 minutes).
- **Never blocked:** Callers on the home network, the local machine (loopback), and configured trusted proxies are never trapped or blocked.

### Block length and memory-only storage

- **Block duration:** By default, a trapped scanner is blocked for 3 days. You can set the block duration between 0 and 9999 days in the Server Manager security settings or via `PUT /api/v1/system/scanner-settings` (`blockDays`).
- **0 = until removed:** Setting `blockDays` to 0 means blocks remain active until an administrator removes them manually.
- **A restart ends every block:** Blocks are stored in memory only. They are keyed using HMAC-SHA-256 with a daily rotating salt; no IP addresses are ever written to disk, databases, or logs. Because storage is in memory only, a server restart ends every block, including blocks set to last until removed (`blockDays` = 0).

### Viewing and removing blocks

Server administrators on the admin port can inspect and manage active blocks:

- **In Server Manager:** Open Settings > Security to view active blocks (showing an opaque identifier, block reason, and timestamps, but never raw IP addresses). You can unblock any entry with a click.
- **Via the API:** Admins can list blocks with `GET /api/v1/system/blocks` and remove a specific block with `DELETE /api/v1/system/blocks/{id}` or clear all blocks with `DELETE /api/v1/system/blocks`.

### Switching scanner protection off

Scanner traps and blocks can be switched off entirely:

- In Server Manager: Toggle the scanner switch off under Settings > Security.
- Via the API: Send `PUT /api/v1/system/scanner-settings` with `{"enabled": false}` on the admin port.
- In configuration: Set `Stratos:Security:Scanners:Enabled` to `false` in `appsettings.json` or environment variables.

When switched off, probe paths receive an immediate plain `404 Not Found` without any tarpit delay, and no callers are blocked.

