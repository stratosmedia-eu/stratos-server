# Stratos install and administration guide

This guide walks you through installing and administering Stratos Media Server (SMS) on Docker,
Unraid, Synology NAS, Proxmox VE (LXC), and Windows. It covers the first-run wizard, backup and
restore procedures, and troubleshooting.

---

## 1. Before you begin: ports and paths

Stratos uses these TCP and UDP network ports and three storage paths:

| Port | Protocol | Purpose |
|---|---|---|
| **8790** | TCP | Stratos API and Server Manager web app (`/admin`) |
| **8791** | TCP | Server administration (home network only, never forward it: [Admin access](admin-access.md)) |
| **8096** | TCP | Jellyfin-compatible API (for Jellyfin client apps) |
| **5353** | UDP | mDNS LAN discovery (`_stratos._tcp`) for Stratos apps (requires host networking) |
| **7359** | UDP | LAN discovery for Jellyfin apps (requires host networking) |

| Container path | Host purpose | Back up? | Notes |
|---|---|---|---|
| `/config` | Identity key, database, settings, logs | **Yes** | Must be writable by user `app` (UID 1654) |
| `/cache` | Transcoded video chunks, resized posters | **No** | Writable by UID 1654; safe to delete anytime |
| `/media` | Your media folders (movies, TV, music) | (Your files) | Mount read-only (`:ro`) |

> **User & permissions:** Inside the official Docker container, Stratos runs as an unprivileged user
> `app` with **UID 1654** and **GID 1654**. Host folders mounted to `/config` and `/cache` must be writable
> by UID 1654, or you can specify `user: "<uid>:<gid>"` in Docker Compose.

---

### HTTPS and HSTS

A default install answers on plain HTTP, which is fine inside your home network. For HTTPS, put a reverse proxy with a
certificate in front (it then sets its own security headers), or give the server a certificate itself. When the server
serves HTTPS itself, it sends the HSTS header on those responses automatically; on plain HTTP it sends none. Apps accept
plain `http://` only for private addresses and ask for `https://` for a server on the internet (D-40).

### Logs

The server writes one log file per day to the log folder (`/config/logs` in Docker). A file rolls over to a new one at
2 MB and files are kept 30 days. Change both with `Stratos:LogMaxFileMegabytes` (1 to 100) and `Stratos:LogRetainDays`
(1 to 365); a restart applies them. The logs hold no passwords, tokens, e-mail addresses or client addresses.

## 2. Installation methods

### The three server installation layouts

Stratos Media Server ships in three supported server layouts (DECISIONS D-46):

1. **The official Docker image** (`stratos-sms`): The standard, self-contained deployment for Linux hosts, Unraid, Synology NAS, and Windows containers. Bundles the .NET runtime, `jellyfin-ffmpeg`, and all required libraries. See [docker.md](docker.md) and [Method A: Docker and Docker Compose](#method-a-docker-and-docker-compose-linux) below.
2. **Native LXC container without Docker** (for example a Proxmox VE template, planned as REL-17): Runs directly on the LXC Linux userland with native .NET 10 and system services. Recommended for homelab administrators who want minimal container overhead and direct hardware access without running a Docker daemon. See [Method D: Proxmox VE (LXC Container)](#method-d-proxmox-ve-lxc-container).
3. **Docker inside an LXC container (Nested Docker)**: Runs the official Docker image inside an unprivileged LXC container (with nesting enabled). Recommended when you manage services through Docker Compose but host them on a Proxmox cluster where LXC provides storage quotas, backups, and network isolation.

#### When to pick which layout

| Layout | Best when | Advantages | Considerations |
|---|---|---|---|
| **Docker image** | Any standard Linux server, VPS, NAS, or desktop | Fastest setup, reproducible updates, isolated dependencies | Needs Docker installed on the host |
| **Native LXC** | Proxmox VE, Debian LXC, or low-overhead homelabs | Zero Docker daemon overhead, native systemd service management, direct LAN bridge IP | Requires installing .NET 10 and `jellyfin-ffmpeg` into the LXC template (automated in planned REL-17 template) |
| **Docker inside LXC** | Proxmox users who prefer Docker Compose workflows | Combines Proxmox snapshot backups / ZFS storage with Docker Compose reproducibility | Requires enabling `nesting=1` in the LXC configuration |

For digital TV tuner passthrough (USB `/dev/dvb`) across each layout, see the [Live TV Tuners guide](live-tv-tuners.md).

---

### Method A: Docker and Docker Compose (Linux)

Docker Compose is the recommended way to run Stratos on any standard Linux system (Ubuntu, Debian, Fedora, Arch).

1. Create a folder for Stratos on your host and create `docker-compose.yml`:

   ```yaml
   services:
     stratos:
       image: stratos-sms:local # or published registry image
       container_name: stratos
       restart: unless-stopped
       ports:
         - "8790:8790"
         - "8096:8096"
       # To enable automatic LAN discovery (mDNS / UDP 7359), uncomment host networking:
       # network_mode: host
       volumes:
         - /opt/stratos/config:/config
         - /opt/stratos/cache:/cache
         - /mnt/media:/media:ro
   ```

   *(By default, Stratos uses a built-in SQLite database in `/config/database/stratos.db`. For PostgreSQL, see [Running with PostgreSQL](#running-with-postgresql) below.)*

2. Create the host directories and ensure UID 1654 has write permissions:

   ```bash
   sudo mkdir -p /opt/stratos/config /opt/stratos/cache
   sudo chown -R 1654:1654 /opt/stratos/config /opt/stratos/cache
   ```

3. Start the container:

   ```bash
   docker compose up -d
   ```

4. Proceed to [3. First-run setup wizard](#3-first-run-setup-wizard).

#### Running with PostgreSQL

If you prefer PostgreSQL instead of SQLite, use the root [`docker-compose.yml`](../../docker-compose.yml):
1. Place `STRATOS_DB_PASSWORD=<your-secure-password>` in `.env` next to `docker-compose.yml`.
2. Ensure the `postgres` database service is configured.
3. Start both services with `docker compose up -d`.

---

### Method B: Unraid

1. Open the Unraid web interface and navigate to the **Docker** tab.
2. Click **Add Container** at the bottom (or use the Docker Compose Manager plugin):
   - **Name:** `stratos`
   - **Repository:** `stratos-sms:local` (or published image tag)
   - **Network Type:** `Host` (recommended for automatic LAN player discovery) or `Bridge`
   - If using `Bridge`, add two port mappings:
     - Container Port `8790` → Host Port `8790` (TCP)
     - Container Port `8096` → Host Port `8096` (TCP)
   - Add Path Mappings:
     - Container Path `/config` → Host Path `/mnt/user/appdata/stratos/config` (Read/Write)
     - Container Path `/cache` → Host Path `/mnt/user/appdata/stratos/cache` (Read/Write)
     - Container Path `/media` → Host Path `/mnt/user/media` (Read-Only)
3. **Permissions:** In Unraid's terminal, grant write access to UID 1654 for the appdata folder:
   ```bash
   mkdir -p /mnt/user/appdata/stratos/config /mnt/user/appdata/stratos/cache
   chown -R 1654:1654 /mnt/user/appdata/stratos
   ```
   *(Alternatively, in the container template under "Extra Parameters", add `--user 99:100` to run as Unraid's `nobody:users`.)*
4. Click **Apply**. Once started, proceed to [3. First-run setup wizard](#3-first-run-setup-wizard).

---

### Method C: Synology NAS (DSM 7.2+ Container Manager)

1. Open **File Station** on your Synology NAS:
   - Create a folder `docker/stratos/config` and `docker/stratos/cache`.
   - Right-click `docker/stratos`, select **Properties** → **Permissions**, and do **not** give `Everyone` access (the folder holds the server's identity key). Instead run the container as your Synology user: find its IDs with `id <user>` over SSH and set `user: "<uid>:<gid>"` in the project's compose file, so that user owns `config` and `cache`.
2. Open **Container Manager**:
   - Go to **Project** → Click **Create**.
   - **Project Name:** `stratos`
   - **Path:** `/docker/stratos`
   - **Source:** Create `docker-compose.yml` and paste the Docker Compose configuration from [Method A](#method-a-docker-and-docker-compose-linux).
   - Set the media folder to your Synology share (e.g. `/volume1/video:/media:ro`).
3. Click **Next** and finish the wizard. The project will start automatically.
4. Proceed to [3. First-run setup wizard](#3-first-run-setup-wizard).

---

### Method D: Proxmox VE (LXC Container)

You can run Stratos inside a Debian 12 or Ubuntu 24.04 LXC container.

1. Create an LXC container in Proxmox (e.g. template `debian-12-standard`).
   - If using unprivileged LXC with Docker: enable **Nesting** and **keyctl** under Container Options → Features.
   - If running natively with .NET: install the ASP.NET Core 10 runtime, `fpcalc`, and **jellyfin-ffmpeg** (recommended for hardware tone-mapping, subtitle burn-in, and HDR/Dolby Vision support):
     - **Option 1 (Fetch script):** Download and verify the pinned portable `jellyfin-ffmpeg` build directly into the server's bundled `ffmpeg` folder (or `/usr/lib/jellyfin-ffmpeg`). See [`scripts/ffmpeg/README.md`](../../scripts/ffmpeg/README.md) for how the scripts work and how to move to a new jellyfin-ffmpeg release:
       ```bash
       apt update && apt install -y curl xz-utils ca-certificates libchromaprint-tools libicu-dev
       bash scripts/ffmpeg/fetch-jellyfin-ffmpeg.sh /usr/lib/jellyfin-ffmpeg
       ```
     - **Option 2 (Jellyfin's Debian/Ubuntu package):** If you have Jellyfin's official apt repository configured (`jellyfin-ffmpeg8`), it installs `ffmpeg` and `ffprobe` to `/usr/lib/jellyfin-ffmpeg/`, where Stratos finds it automatically.
     - **Option 3 (Distribution FFmpeg):** Install Debian's standard `ffmpeg` package (`apt install -y ffmpeg`) or point Stratos at any other FFmpeg via `STRATOS_FFMPEG_PATH` or `Ffmpeg:Path`.
2. Mount your storage pool to the LXC container in `/etc/pve/lxc/<ID>.conf`:
   ```text
   mp0: /tank/media,mp=/media,ro=1
   ```
3. Because LXC containers have their own IP on your LAN bridge (`vmbr0`), broadcast discovery (mDNS on UDP 5353 and Jellyfin discovery on UDP 7359) works out of the box without special network mapping.
4. Start the service or Docker container, then proceed to [3. First-run setup wizard](#3-first-run-setup-wizard).

---

### Method E: Windows (Native)

Stratos can run directly on Windows 10/11 or Windows Server.

1. **Prerequisites:**
   - Install the [.NET 10 ASP.NET Core Runtime](https://dotnet.microsoft.com/download) (x64).
   - **FFmpeg (`jellyfin-ffmpeg` recommended):**
     - **Option 1 (Fetch script):** Run the PowerShell fetch script to download and verify the pinned portable `jellyfin-ffmpeg` build into the server's bundled `ffmpeg` folder (`C:\Stratos\Server\ffmpeg`):
       ```powershell
       pwsh scripts/ffmpeg/fetch-jellyfin-ffmpeg.ps1 -TargetDir "C:\Stratos\Server\ffmpeg"
       ```
     - **Option 2 (Existing Jellyfin Server install):** If Jellyfin Server is installed in its default location (`C:\Program Files\Jellyfin\Server\`), Stratos automatically detects and uses its `ffmpeg.exe` and `ffprobe.exe` when `-version` identifies it as a `Jellyfin` build.
     - **Option 3 (Custom FFmpeg):** Put any `ffmpeg.exe` and `ffprobe.exe` on your system `PATH`, or point Stratos at a specific directory or executable via `$env:STRATOS_FFMPEG_PATH = "C:\Tools\ffmpeg"` or `"Ffmpeg": { "Path": "C:\\Tools\\ffmpeg" }` in `appsettings.json`.
   - Download `fpcalc.exe` (Chromaprint) for audio intro detection and place it on your `PATH`.
2. **Download & Run:**
   - Extract the Stratos MediaServer binaries to `C:\Stratos\Server`.
   - Open PowerShell or Command Prompt:
     ```powershell
     cd C:\Stratos\Server
     dotnet Stratos.MediaServer.dll
     ```
3. **Data directory:** By default on Windows, Stratos stores identity, database, and settings in:
   ```text
   %LOCALAPPDATA%\Stratos
   ```
   *(Usually `C:\Users\<YourUser>\AppData\Local\Stratos\database\stratos.db`). To store data in a custom folder, set `$env:STRATOS_DATA_DIR = "C:\Stratos\Data"` before starting.*
4. **Firewall:** When prompted by Windows Defender Firewall, allow Stratos on Private networks for TCP ports 8790 and 8096.
5. *(Optional)* To run as an automatic background Windows Service, use [NSSM](https://nssm.cc/):
   ```powershell
   nssm install Stratos "dotnet.exe" "C:\Stratos\Server\Stratos.MediaServer.dll"
   nssm start Stratos
   ```

---

### FFmpeg discovery order (all platforms)

On every platform (Docker, Unraid, Synology, Proxmox LXC, Linux, macOS, and Windows), Stratos locates `ffmpeg` and `ffprobe` in this order:

1. **Configuration (`Ffmpeg:Path`)** in `appsettings.json` (or `Ffmpeg__Path` environment variable).
2. **`STRATOS_FFMPEG_PATH`** environment variable (points to the `ffmpeg` executable or the directory containing `ffmpeg` and `ffprobe`).
3. **Bundled `ffmpeg` folder** below the server application directory (`<app-dir>/ffmpeg`, the default target of `scripts/ffmpeg/fetch-jellyfin-ffmpeg.sh` and `scripts/ffmpeg/fetch-jellyfin-ffmpeg.ps1`, or `Ffmpeg:BundledDir`).
4. **Standard `jellyfin-ffmpeg` system locations:**
   - Linux (Debian/Ubuntu package): `/usr/lib/jellyfin-ffmpeg/`
   - Windows (Jellyfin Server installer): `C:\Program Files\Jellyfin\Server\` (used only when `ffmpeg.exe -version` reports a `Jellyfin` build)
   - macOS (Jellyfin Server `.app` bundle): `/Applications/Jellyfin.app/Contents/MacOS/` or `/Applications/Jellyfin Server.app/Contents/MacOS/` (or run `bash scripts/ffmpeg/fetch-jellyfin-ffmpeg.sh` on macOS Intel/Apple Silicon)
5. **System `PATH`**.

> **Note:** Setting `Ffmpeg:Path` or `STRATOS_FFMPEG_PATH` is explicit: if the configured path is missing or unusable, Stratos reports the error at startup instead of silently falling back to another FFmpeg on the system. In Docker (including Unraid and Synology Container Manager), you can use a custom FFmpeg by mounting it into the container and setting `STRATOS_FFMPEG_PATH` to its path.

---

## 3. First-run setup wizard

Once Stratos is running, open your web browser and go to:
```text
http://<server-ip>:8790/admin
```

### The setup code

Stratos protects an unclaimed server from unauthorized access:
- **Same machine (localhost):** If you open `http://localhost:8790/admin` on the server machine itself, no setup code is required.
- **Over the home network (LAN):** You must enter the **setup code**.

#### Where to find the setup code
- **In Docker / Container logs:**
  ```bash
  docker compose logs stratos
  ```
  Look for the line:
  ```text
  This server has no admin account yet. … From another machine you need the setup code ABCD-EFGH-JKLM. It is valid for 30 minutes …
  ```
- **In the data directory file:** Read `setup-code.txt` located in `/config/setup-code.txt` (or `%LOCALAPPDATA%\Stratos\setup-code.txt` on Windows).

> **Note:** The setup code is valid for **30 minutes**. Upper or lower case and dashes are optional (e.g. `abcdefghijklm`). If the code expires, restart Stratos (`docker compose restart stratos`) to generate a new one.

### Completing the wizard
1. **Regional settings:** Select your time zone (e.g. `Europe/Zagreb`), time format (12-hour or 24-hour), date format, and system language.
2. **Admin account:** Enter your administrator email and a strong password.
   - Passwords must be at least **14 characters** and contain an uppercase letter, lowercase letter, number, and special character.
3. Click **Finish**. The server is now claimed!
   - The `setup-code.txt` file is permanently deleted.
   - The setup endpoints are disabled and return `404` to prevent any further setup requests.

---

## 4. Backup and restore

> **Comprehensive guide:** See [Backing up and restoring Stratos](backups.md) for full details on creating and restoring encrypted backups with the built-in CLI (`backup create` / `backup restore`), encryption details (D-41), and the passphrase rule.

### What to back up
To fully protect your server configuration, libraries, user accounts, and watch history, back up your **data directory** (`/config` in Docker or `STRATOS_DATA_DIR`):

| Directory / File | Description | Critical? |
|---|---|---|
| `identity/server.id` | Server unique identifier | **Yes** |
| `identity/server.key` | Ed25519 private key (encrypted) | **Yes** |
| `keys/` | ASP.NET Core Data Protection key ring | **Yes** (MUST accompany `server.key`) |
| `storage-credentials/` | Encrypted network share (SMB) passwords | **Yes** |
| `database/stratos.db` | SQLite database (all libraries, users, history) | **Yes** (if using SQLite) |
| PostgreSQL database | SQL dump (`pg_dump`) | **Yes** (if using PostgreSQL) |

> [!CAUTION]
> **Always back up `identity/server.key` and `keys/` together!**
> `server.key` is encrypted using the key ring in `keys/`. If you restore `server.key` without the matching `keys/` directory, the server cannot decrypt its identity and will refuse to start.

### What NOT to back up
- `/cache`: Holds temporary transcoded video segments and image caches. It will regenerate automatically.
- `/logs`: Diagnostic log files.

### Backup procedure
1. **SQLite:** Stop Stratos (`docker compose stop stratos`) to ensure the write-ahead log (`stratos.db-wal`) checkpoints to disk, then archive the `/config` folder:
   ```bash
   tar -czvf stratos-backup-$(date +%F).tar.gz /opt/stratos/config
   ```
2. **PostgreSQL:** If running with PostgreSQL, create a database dump alongside the `/config` folder:
   ```bash
   docker exec -t stratos-postgres pg_dump -U stratos -d stratos > stratos-db-$(date +%F).sql
   ```

### Restore procedure
1. Stop Stratos (`docker compose down`).
2. Restore your archived files into the `/config` directory.
3. Ensure file permissions are restricted to the server user:
   ```bash
   sudo chown -R 1654:1654 /opt/stratos/config
   sudo chmod 700 /opt/stratos/config/identity /opt/stratos/config/keys
   sudo chmod 600 /opt/stratos/config/identity/server.key
   ```
4. If using PostgreSQL, restore the database:
   ```bash
   docker exec -i stratos-postgres psql -U stratos -d stratos < stratos-db-backup.sql
   ```
5. Start Stratos (`docker compose up -d`).

---

## 5. Administration and troubleshooting

Stratos includes a command-line interface directly inside the server executable (`Stratos.MediaServer.dll`).

### Built-in CLI commands

Run CLI commands directly inside your running container using `docker exec`:

```bash
docker exec -it stratos dotnet Stratos.MediaServer.dll <command>
```
*(On Windows, run `dotnet Stratos.MediaServer.dll <command>` in your server folder).*

| Command | Action |
|---|---|
| `diag export [<file.zip>]` | Generates a sanitized diagnostics bundle (zip) containing server versions, FFmpeg info, settings, and recent logs with all passwords, tokens, emails, and folder paths stripped out. |
| `admin reset-password <email>` | Interactively resets an account password and invalidates all existing sessions. |
| `admin reset-password <email> --password-stdin` | Non-interactive password reset: `echo "NewPass#2026!" \| docker exec -i stratos dotnet Stratos.MediaServer.dll admin reset-password admin@example.com --password-stdin` |
| `urls` | Displays all reachable HTTP and Jellyfin URLs on your local network interfaces. |
| `identity show` | Displays the server's unique ID and Ed25519 public key. |
| `scan <library> [--full]` | Triggers an immediate rescan of a library by name or ID. |
| `plugins list` | Lists all built-in and external plugins and their current status. |
| `backup create [<file>] [--passphrase-stdin]` | Creates an encrypted backup containing database, identity key, Data Protection keys, and settings. |
| `backup restore <file> [--passphrase-stdin]` | Restores an encrypted backup onto a fresh data directory. |

---

### Common issues and solutions

#### 1. "Permission denied" opening `/config` or database
- **Cause:** The host directory mounted to `/config` is owned by `root` or another user, preventing container user `app` (UID 1654) from writing.
- **Fix:** Run `sudo chown -R 1654:1654 /path/to/config /path/to/cache`.

#### 2. "Setup code has expired" (`setup.codeExpired`) or invalid (`setup.codeInvalid`)
- **Cause:** The setup code expired after 30 minutes, or the server was restarted after the code was printed.
- **Fix:** Restart the server (`docker compose restart stratos`) and inspect the latest logs (`docker compose logs stratos`) to read the freshly issued code.

#### 3. Client apps cannot find the server automatically on LAN
- **Cause:** Broadcast discovery (mDNS on UDP 5353 and Jellyfin client discovery on UDP 7359) cannot cross Docker's default bridge NAT network.
- **Fix:** Use `network_mode: host` in `docker-compose.yml`, or manually enter your server's IP address and port in the player app: `http://<server-ip>:8790`.

#### 4. Server fails to start with "server.key cannot be decrypted"
- **Cause:** The `identity/server.key` file was restored without its corresponding `keys/` Data Protection key ring folder, or `keys/` is corrupted.
- **Fix:** Restore both `identity/` and `keys/` from the same backup. If you have no backup of `keys/`, delete the `identity` folder. The server will generate a fresh server identity on next start (all client players will need to sign in again).

#### 5. Transcoding performance
- **Status:** Stratos Media Server v1 uses optimized software transcoding via FFmpeg. Hardware transcoding (GPU passthrough via `/dev/dri` and NVIDIA runtime) is detailed in [gpu-passthrough.md](gpu-passthrough.md).

---

## 6. Related guides

- [File and folder naming guide](naming.md)
- [Reverse proxy setup (Caddy, nginx, Traefik, NPM, Cloudflare)](reverse-proxy.md)
- [Connecting media on a NAS (SMB network shares)](media-on-a-nas.md)
- [Server identity and security](server-identity.md)
- [Jellyfin client compatibility](jellyfin-clients.md)
- [First-run setup security details](first-run-setup.md)
- [Backing up and restoring Stratos](backups.md)
- [You host friends: your duties](you-host-friends.md)
- [Records of processing](records-of-processing.md)
