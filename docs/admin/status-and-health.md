<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Status, health, and diagnostics

Stratos provides complete operational visibility for administrators without telemetry, phone-home mechanisms, or external cloud dependencies (D-25, D-30, OPS-02).
This guide explains the lightweight `/status` page, the Server Manager (SSM) health dashboard, and the sanitized diagnostics bundle.

---

## 1. The status page (`/status`)

Stratos serves a lightweight, server-rendered status page at `/status` directly on the server:

- **Resource footprint:** A single HTML page of a few kilobytes with inline styles. It loads no external fonts, scripts, or stylesheets (D-25).
- **Auto-refresh:** Refreshes automatically every 10 seconds using standard HTTP meta refresh headers.
- **Display friendly:** Formatted for phones, tablets, and always-on wall displays. Available in all supported languages.

### Who sees what (D-30 access control)

To protect household privacy, access to `/status` and `GET /api/v1/system/status` is strictly tiered:

| Caller / Location | Access level | What is shown |
|---|---|---|
| **Home network (unauthenticated)** | **Counts only** | Number of active streams, active transcodes, running/queued/failed background jobs, and enabled outside services. **No user names, profile names, or media titles are displayed.** |
| **Home network (Server Admin)** | **Full status** | Counts plus active stream methods (direct play vs transcode reason and item ID), server version, uptime, and free space on the data and cache disks. |
| **Home network (Status Viewer role)** | **Full status** | Dedicated read-only role intended for wall dashboards. Can sign in to view full status without having administrative rights to manage the server. |
| **Remote (outside home network)** | **Hidden (404)** | Returns a plain `404 Not Found` by default. If remote access is explicitly enabled, full status is available only after signing in as an admin or status viewer. |

### Configuration options

In `appsettings.json` or environment variables under `Stratos:Status`:
- `HomeNetworkCountsEnabled` (default `true`): Enables unauthenticated count-only visibility on your home network. Can be switched off if you prefer `/status` to require sign-in even at home.
- `RemoteAccessEnabled` (default `false`): Enables status access from outside your home network for signed-in admins and status viewers.

---

## 2. Server Manager (SSM) health view

In the Stratos Server Manager app (desktop, mobile, or web), administrators can inspect system health in real time under **Dashboard > Health**:

- **Database & migrations:** Confirms SQLite or PostgreSQL connectivity and that all forward database migrations are applied.
- **Media Engine (FFmpeg):** Reports toolchain status, binary version, detected hardware acceleration (VA-API, NVENC, QSV, VideoToolbox, AMF), and available video encoders and decoders.
- **ICU & localization:** Confirms internationalization data is loaded.
- **Storage volume thresholds:**
  - **Healthy:** Sufficient free space on data and cache volumes.
  - **Degraded:** Free space falls below **1 GiB**.
  - **Unhealthy:** Free space falls below **100 MiB**.
- **Job runner:** Displays active, queued, and failed jobs. Any failed job sets the job component to Degraded.
- **Relay:** Shows federation and relay connection status (reports `notConfigured` when relay is not in use).

The health view queries `GET /api/v1/system/health` on the admin port. It shares the same read model as the status page, performing no duplicate background work and zero external network calls.

---

## 3. The diagnostics bundle (ADM-02, OPS-02)

When requesting support or diagnosing a tricky playback issue, you can export a diagnostics bundle. The bundle is a standard `.zip` archive containing system facts and recent logs with sensitive information systematically redacted.

### How to export the bundle

1. **In Server Manager:** Navigate to **Dashboard > Health** and click **Save bundle**. Choose a destination on your device.
2. **Via Docker CLI:**
   ```bash
   docker exec -it stratos dotnet Stratos.MediaServer.dll diag export /config/diagnostics.zip
   ```
3. **Via native terminal:**
   ```bash
   dotnet Stratos.MediaServer.dll diag export
   ```
4. **Via the Admin API:** Server admins can download the stream from `GET /api/v1/system/diagnostics` on the admin port.

### What is inside the bundle

| File | Contents |
|---|---|
| `summary.txt` | Stratos version, .NET runtime description, OS architecture, processor count, container status, installed plugins and states, FFmpeg capabilities, and library names with root online/offline status. |
| `configuration.txt` | Effective server configuration options across `Stratos`, `Plugins`, `Database`, `Logging`, `Kestrel`, and `urls`. |
| `logs/*.log` | Up to 2,000 lines from each of the 3 newest server log files. |

### What is NEVER in the bundle

Stratos guarantees strict privacy and security by stripping out sensitive data before the archive is written:

- **Private keys:** `identity/server.key` and `identity/server.id` are never read or included.
- **Data Protection keys:** The `keys/` directory is never included.
- **Storage credentials:** Network share (SMB) passwords and secret files are omitted.
- **Databases:** The SQLite database file (`stratos.db`) and PostgreSQL tables are never bundled.
- **User accounts & watch history:** User emails, password hashes, playback positions, and watch history are excluded.
- **Secrets & tokens:** Any configuration setting with a key containing password, secret, token, key, or credential is masked as `***`.
- **File paths:** System paths are replaced with generic labels (`<data>`, `<cache>`, `<logs>`, `<home>`, `<root 1>`, `<root 2>`).

### Strict privacy guarantee

The diagnostics bundle **never leaves the server automatically**. Stratos has no background crash reporters, telemetry collectors, or automated log uploaders.

A diagnostics archive leaves your server only when you manually export it and choose to send it to a developer or community forum. You can open and inspect the contents of the `.zip` file at any time before sharing.
