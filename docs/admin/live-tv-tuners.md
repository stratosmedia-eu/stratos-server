<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Live TV Tuner Setup & Passthrough Guide

> **Status:** Live TV is planned (post-v1, DECISIONS D-29, D-46, D-47). This guide documents the hardware and container architecture so administrators can prepare their host systems and tuners.

This guide explains how to connect digital TV tuners (DVB-T2, DVB-C, DVB-S2, ATSC) to Stratos Media Server and its TV tuner backends across the three supported installation layouts:

1. **Docker container** on a Linux host
2. **Native LXC container** (such as a Proxmox VE unprivileged container)
3. **Docker inside an LXC container** (nested Docker)

---

## 1. Tuner Architecture Overview

Stratos does not include low-level Linux kernel DVB driver code in its core server process (DECISIONS D-47). Tuners interface with Stratos through two primary paths:

```
┌─────────────────────────────────┐       ┌─────────────────────────────────┐
│       Network TV Tuner          │       │          USB / PCIe Tuner       │
│    (e.g. HDHomeRun Quatro)      │       │     (e.g. Hauppauge WinTV)      │
└────────────────┬────────────────┘       └────────────────┬────────────────┘
                 │                                         │
                 │ Local Network                           │ Linux Kernel (/dev/dvb)
                 │ HTTP / UDP                              │ & Host Firmware
                 ▼                                         ▼
┌─────────────────────────────────┐       ┌─────────────────────────────────┐
│     Stratos Media Server        │       │       TVHeadend Service         │
│     (HDHomeRun client)          │       │  (manages RF tuning & multiplex)│
└─────────────────────────────────┘       └────────────────┬────────────────┘
                 ▲                                         │
                 │              HTTP Streams / M3U / XMLTV │
                 └─────────────────────────────────────────┘
```

1. **Network Tuners (HDHomeRun):**
   - Standalone hardware connected directly to your local network switch via Ethernet.
   - Expose their channel lineup and transport streams over HTTP/UDP.
   - Require **no kernel drivers**, **no device passthrough**, and **no host permissions**.

2. **USB & PCIe Tuners (via TVHeadend):**
   - Physical USB dongles or PCIe cards plugged into the server.
   - Managed by the Linux kernel's `dvb-core` subsystem and exposed as `/dev/dvb/adapterX/*`.
   - Handled by a TV backend such as **TVHeadend**, which tunes frequencies and passes streams to Stratos over HTTP or M3U/XMLTV feeds.
   - Require device passthrough into the container running the backend or Stratos.

---

## 2. Host Prerequisites for USB Tuners

USB tuners require proper kernel modules and proprietary demodulator firmware loaded on the **host** operating system before containers can access them.

### A. Host Kernel Drivers
Modern European DVB-T2/C tuners (such as the recommended Hauppauge WinTV-dualHD, EU Model 01590) use mainline Linux drivers:
- **Bridge driver:** `em28xx`
- **Demodulator driver:** `si2168`
- **Tuner driver:** `si2157`

When plugged in, the kernel creates device nodes under `/dev/dvb/`:
```bash
ls -la /dev/dvb
```
A dual-tuner device shows `adapter0` and `adapter1`. Each adapter folder contains:
- `frontend0` (tuning and signal lock)
- `demux0` (transport stream PID filter)
- `dvr0` (MPEG-TS data stream)

### B. Firmware Files
Demodulator and tuner chips load proprietary microcode at initialization. On Debian and Ubuntu hosts, install the firmware packages:
```bash
sudo apt update
sudo apt install linux-firmware dvb-tools
```
If `dmesg` reports missing firmware (for example `si2168: direct firmware load failed with error -2`), download the matching `.fw` file (e.g. `dvb-demod-si2168-b40-01.fw`) and place it in the host's `/lib/firmware/` directory, then replug the tuner.

### C. Host Group Permissions
Device nodes in `/dev/dvb/` are owned by `root:video` with permissions `0660`. Identify the numeric GID of the `video` group on your host:
```bash
getent group video | cut -d: -f3
```
On Debian and Ubuntu, this is usually GID `44`.

---

## 3. Layout 1: Standalone Docker (Docker Compose)

In a standard Docker environment, kernel drivers run on the host. You pass `/dev/dvb` into the container and assign the host's `video` group.

### Docker Compose Example
```yaml
services:
  tvheadend:
    image: lscr.io/linuxserver/tvheadend:latest
    container_name: tvheadend
    restart: unless-stopped
    environment:
      - PUID=1000
      - PGID=1000
      - TZ=Europe/Zagreb
    devices:
      - /dev/dvb:/dev/dvb
    group_add:
      - "44" # Replace with host 'video' GID from 'getent group video'
    volumes:
      - /opt/tvheadend/config:/config
      - /opt/tvheadend/recordings:/recordings
    ports:
      - "9981:9981" # Web UI and HTTP stream server
      - "9982:9982" # HTSP protocol
```

Verify inside the container that the adapters are accessible:
```bash
docker exec -it tvheadend ls -l /dev/dvb
```

---

## 4. Layout 2: Native LXC Container (Proxmox VE)

An unprivileged LXC container cannot access host hardware devices by default. You must grant the container access through cgroup rules and bind-mount the device.

### Step 1: Identify Device Major Number
Linux DVB devices use character major number **212**. Confirm this on the host:
```bash
ls -l /dev/dvb/adapter0/
# Output shows major 212:
# crw-rw----+ 1 root video 212, 0 ... frontend0
```

### Step 2: Edit Container Configuration
On your Proxmox VE host, open the container configuration file (`/etc/pve/lxc/<CTID>.conf`):

```ini
# Allow container to access DVB character devices (major 212)
lxc.cgroup2.devices.allow: c 212:* rwm

# Bind-mount the /dev/dvb directory into the container
lxc.mount.entry: /dev/dvb dev/dvb none bind,optional,create=dir 0 0
```

### Step 3: Handle Permissions
Because unprivileged containers map UIDs and GIDs (root in container is UID 100000 on host), the container user cannot read nodes owned by host GID 44 unless permissions allow it.

You can configure a host udev rule (`/etc/udev/rules.d/99-dvb-permissions.rules`) to make the device readable by all local users:
```udev
KERNEL=="dvb*", SUBSYSTEM=="dvb", MODE="0666"
```
Reload udev rules on the host:
```bash
sudo udevadm control --reload-rules && sudo udevadm trigger
```

Restart the container:
```bash
pct restart <CTID>
```

Verify inside the LXC container:
```bash
ls -la /dev/dvb
```

---

## 5. Layout 3: Docker inside an LXC Container (Nested Docker)

When running Docker inside a Proxmox LXC container:

1. **Host to LXC:** Follow Layout 2 above so the Proxmox host passes `/dev/dvb` into the LXC container.
2. **Enable Nesting:** Ensure the LXC container has nesting enabled in Proxmox:
   ```ini
   features: nesting=1
   ```
3. **LXC to Docker:** Inside the LXC container, configure your Docker Compose service with the standard device mapping:
   ```yaml
   devices:
     - /dev/dvb:/dev/dvb
   ```
   Because device permissions were set to `0666` or mapped to the LXC container's video group, Docker containers inside the LXC will access the tuner cleanly.

---

## 6. Network Tuners (Zero Passthrough)

Network tuners such as the **SiliconDust HDHomeRun** (e.g. FLEX QUATRO, Model HDFX-4DT) or network SAT>IP servers require no local USB drivers, no major device numbers, and no host permissions:

1. Plug the tuner into your home network router or switch with an Ethernet cable.
2. Connect your TV antenna or cable feed to the tuner.
3. Stratos or your TV backend discovers the tuner over the local network via HTTP (`http://<tuner-ip>/discover.json`) and UDP.
4. Channel lineups and MPEG-TS streams are pulled directly over the network:
   - Lineup: `http://<tuner-ip>/lineup.json`
   - Stream: `http://<tuner-ip>:5004/auto/v<channel_number>`

For servers running behind a reverse proxy or in isolated Docker bridge networks, ensure the container can reach the tuner's local IP on the home network.

---

## 7. Connecting Tuners to Stratos (Planned)

Once Live TV support is enabled in Stratos:

- **HDHomeRun Tuners:** Configured in the Stratos admin settings by entering the tuner IP or letting automatic network discovery find it.
- **TVHeadend Link:** Stratos connects to your TVHeadend server's HTTP export:
  - Channel playlist: `http://<tvheadend-ip>:9981/playlist/channels.m3u`
  - XMLTV guide: `http://<tvheadend-ip>:9981/xmltv/channels`
- **Access Control:** Live TV access is enabled on a per-account basis by the administrator. Children and guest profiles do not see Live TV unless explicitly permitted.
