<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Running Stratos in Docker

The official image holds the server, jellyfin-ffmpeg, `fpcalc` and the admin app (the first-run wizard at `/admin`).
For the full guide covering Docker, Unraid, Synology, Proxmox LXC, Windows, backup/restore, and troubleshooting, see [install.md](install.md).

## Quick start

1. Copy [`docker-compose.yml`](../../docker-compose.yml) to your machine (it builds the image from a checkout; a published image
   replaces the `build:` line).
2. Create `.env` next to it with `STRATOS_DB_PASSWORD=<a long random password>`, and change `/path/to/media`.
3. `docker compose up -d`, then open `http://<machine>:8790/admin`. The wizard asks for the setup code, which is in the log
   (`docker compose logs stratos`).

Building the image yourself: `bash scripts/docker-build.sh` (version and commit are passed in, so the source link in the server
info names exactly what you run).

## What is where

| Path in the container | Holds | Back it up? |
|---|---|---|
| `/config` | server key, settings, logs, SQLite database (when no PostgreSQL) | yes |
| `/cache` | transcodes, resized images | no |
| `/media` (your mounts) | libraries, mounted read-only | (your media) |

The server runs as the image's user `app`, UID and GID `1654`. A bind-mounted `/config` or `/cache` must be writable by it, or start the container with
`user: "<uid>:<gid>"`.

## Network

- Ports: **8790** (Stratos API and `/admin`), **8096** (Jellyfin-compatible API).
- **Finding the server on the LAN needs host networking.** mDNS (Stratos apps) and UDP 7359 (Jellyfin apps) are broadcasts
  that a published port does not carry. Use `network_mode: host` (then the database host in the compose file is
  `127.0.0.1`) or a macvlan network. Without it everything works, but apps need the address typed by hand.
- Behind a reverse proxy: [reverse-proxy.md](reverse-proxy.md).

## Two compose layouts (D-44)

Stratos supports two layouts for deploying with Docker:
1. **Simple layout:** SMS serves its built-in `/web` directly. Good for development and simple home setups.
2. **Production layout:** The web client runs in its own container behind a reverse proxy, and SMS has its built-in `/web` turned off (`Web__Enabled: "false"`). This gives the smallest attack surface (D-44) and keeps static file serving separate from the media server.

### Layout 1: Simple layout (built-in `/web`)

In this layout, SMS serves the API, the admin wizard (`/admin`), and the built-in web client (`/web`) on port 8790.

```yaml
# docker-compose.yml — Simple layout (built-in /web)
# SMS serves the web client directly at /web on port 8790.

services:
  stratos:
    image: stratosmedia/stratos:latest
    restart: unless-stopped
    ports:
      - "8790:8790"                # Stratos API, /web, /admin
      - "8096:8096"                # Jellyfin-compatible API
    environment:
      # Built-in web client switch (on by default; D-44)
      Web__Enabled: "true"
      # SQLite database in /config (or configure PostgreSQL)
      Database__Provider: sqlite
    volumes:
      - stratos-config:/config     # Identity key, settings, database, logs
      - stratos-cache:/cache       # Transcode cache and resized images
      - /path/to/media:/media:ro   # Media libraries (read-only)

volumes:
  stratos-config:
  stratos-cache:
```

### Layout 2: Production layout (separate web container and reverse proxy)

In production, the web client runs in its own lightweight static container. A reverse proxy (such as Caddy or nginx) terminates HTTPS and routes traffic:
- `/api/` and `/hubs/` go to SMS.
- `/` and `/web` go to the web client container.
- SMS has its built-in `/web` disabled (`Web__Enabled: "false"`), reducing the attack surface (D-44).
- The admin listener remains restricted to the local network or VPN per D-37.

```yaml
# docker-compose.yml — Production layout
# Web client in its own container; SMS built-in /web turned off.
# Reverse proxy terminates TLS and routes API vs web client traffic.

services:
  # 1. Reverse proxy (Caddy example; handles TLS automatically)
  proxy:
    image: caddy:2-alpine
    restart: unless-stopped
    ports:
      - "80:80"
      - "443:443"
    volumes:
      - ./Caddyfile:/etc/caddy/Caddyfile:ro
      - caddy-data:/data
      - caddy-config:/config
    depends_on:
      - stratos
      - web

  # 2. Web client container (static files only)
  web:
    image: stratosmedia/stratos-web:latest
    restart: unless-stopped
    # Internal to Docker network only; not published directly to host

  # 3. Stratos Media Server (media engine and API)
  stratos:
    image: stratosmedia/stratos:latest
    restart: unless-stopped
    # Ports are not published to the internet; reached via proxy service
    expose:
      - "8790"                     # API and SignalR hub
      - "8096"                     # Jellyfin compatibility
    environment:
      # Built-in web client turned OFF to minimize attack surface (D-44)
      Web__Enabled: "false"
      # Trust the reverse proxy on the internal container network
      Stratos__Network__TrustedProxies__0: "172.16.0.0/12"
      Stratos__Network__ExternalUrls__0: "https://stratos.example.org"
      # PostgreSQL database connection
      Database__Provider: postgres
      Database__ConnectionString: "Host=postgres;Database=stratos;Username=stratos;Password=${STRATOS_DB_PASSWORD:?put STRATOS_DB_PASSWORD in .env}"
    volumes:
      - stratos-config:/config     # Identity key, settings, logs
      - stratos-cache:/cache       # Transcode cache
      - /path/to/media:/media:ro   # Media libraries (read-only)
    depends_on:
      postgres:
        condition: service_healthy

  # 4. PostgreSQL database
  postgres:
    image: postgres:17-alpine
    restart: unless-stopped
    environment:
      POSTGRES_DB: stratos
      POSTGRES_USER: stratos
      POSTGRES_PASSWORD: ${STRATOS_DB_PASSWORD:?put STRATOS_DB_PASSWORD in .env}
    volumes:
      - stratos-db:/var/lib/postgresql/data
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U stratos -d stratos"]
      interval: 5s
      timeout: 3s
      retries: 10

volumes:
  caddy-data:
  caddy-config:
  stratos-config:
  stratos-cache:
  stratos-db:
```

Accompanying `Caddyfile` for Layout 2:

```caddy
# Caddyfile for production layout (stratos.example.org)
stratos.example.org {
    # 1. API and real-time hubs route to SMS
    handle /api/* {
        reverse_proxy stratos:8790 {
            flush_interval -1
        }
    }
    handle /hubs/* {
        reverse_proxy stratos:8790 {
            flush_interval -1
        }
    }

    # 2. All other requests (including / and /web) serve the web client container
    handle {
        reverse_proxy web:80
    }
}
```

## Notes

- **FFmpeg build:** The image bundles **jellyfin-ffmpeg** version `8.1.3-1` (installed under `/usr/lib/jellyfin-ffmpeg`, symlinked into `/usr/local/bin`). It is a portable build of FFmpeg with Jellyfin's patches (hardware tone mapping, enhanced subtitle burn-in, HDR metadata handling) compiled under **GPL-3.0-or-later** (`--enable-gpl --enable-version3`). It runs as a separate subprocess and is never linked into Stratos. The exact source code for this release is offered at <https://github.com/jellyfin/jellyfin-ffmpeg/releases/tag/v8.1.3-1> and <https://github.com/jellyfin/jellyfin-ffmpeg/archive/refs/tags/v8.1.3-1.tar.gz>.
- **Using another FFmpeg:** The container sets `STRATOS_FFMPEG_PATH=/usr/lib/jellyfin-ffmpeg` by default. To use a different FFmpeg build, bind-mount your FFmpeg binary or directory into the container and set `STRATOS_FFMPEG_PATH` (or configuration `Ffmpeg:Path`) to that path. For example in `docker-compose.yml`:
  ```yaml
  environment:
    - STRATOS_FFMPEG_PATH=/custom/ffmpeg
  volumes:
    - /host/path/ffmpeg:/custom/ffmpeg:ro
  ```
  Stratos will discover the custom toolchain, check its capabilities with `-version`, and use it instead.
- **ICU:** the image has it and keeps invariant globalization off. Without ICU, titles would sort in byte order; the server
  reports that at `/health/ready` (the `icu` entry is *Degraded*).
- **Healthcheck:** `/health/ready` on port 8790 (not following `Stratos__HttpPort`; change the `HEALTHCHECK` if you move it).
- **Hardware transcoding** (`/dev/dri`) is prepared as a comment in the compose file; for setup instructions covering Intel/AMD and NVIDIA GPUs, see [gpu-passthrough.md](gpu-passthrough.md).
- **Licences:** `jellyfin-ffmpeg` is licensed under GPL-3.0-or-later; `fpcalc` comes from Debian's `libchromaprint-tools` package (LGPL-2.1/MIT). Both run as separate programs. Notices and source links are in [`THIRD-PARTY-NOTICES.md`](../../THIRD-PARTY-NOTICES.md).
