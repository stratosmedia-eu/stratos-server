<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# GPU Passthrough for Hardware Transcoding

This guide provides step-by-step instructions for passing graphics processing units (GPUs) to
Stratos Media Server for hardware-accelerated video decoding, encoding, and HDR tone mapping.

Stratos uses **jellyfin-ffmpeg** (bundled at `/usr/lib/jellyfin-ffmpeg` in the official Docker image),
which includes custom patches for hardware-accelerated subtitle burn-in, zero-copy filters, OpenCL/CUDA
tone mapping, and driver integration across Intel (VA-API / QSV), AMD (VA-API radeonsi / AMF), and
NVIDIA (NVENC / NVDEC / CUDA).

---

## 1. Prerequisites and container user permissions

Inside the official Docker container, Stratos runs as an unprivileged user named `app`:
- **UID:** `1654`
- **GID:** `1654`

On Linux systems, GPU device nodes are created by the kernel under `/dev/dri`:
- `/dev/dri/card0` (Display card interface, typically owned by root with group `video`)
- `/dev/dri/renderD128` (Direct Rendering Manager render node, typically owned by root with group `render`)

For hardware transcoding, the process only needs access to the **render node** (`/dev/dri/renderD128`).
If user `1654` does not belong to the host's `render` group or have read/write access to the device node,
FFmpeg will fail with `Permission denied` when initializing the hardware accelerator.

### Identifying the host `render` GID
Run this command on your host Linux system:
```bash
getent group render | cut -d: -f3
```
Common GID values across distributions:
- **Ubuntu / Debian:** `105` or `110`
- **Arch Linux / Fedora:** `989` or `992`
- **Alpine Linux:** `107`

---

## 2. Docker & Docker Compose (Standard Linux)

### A. Intel and AMD GPUs (`/dev/dri`)

For Intel integrated graphics (QuickSync / HD Graphics / UHD / Iris / Arc) and AMD Radeon GPUs
using the open-source Linux kernel drivers (`i915`, `xe`, `amdgpu`):

1. **Verify device availability on the host:**
   ```bash
   ls -la /dev/dri
   ```
   You should see at least `card0` and `renderD128`.

2. **Configure `docker-compose.yml`:**
   Add `devices` and `group_add` to pass the host device node and the host `render` group ID to user `1654`:

   ```yaml
   services:
     stratos:
       image: stratos-sms:local # or published registry image
       container_name: stratos
       restart: unless-stopped
       ports:
         - "8790:8790"
         - "8096:8096"
       devices:
         - /dev/dri:/dev/dri
       group_add:
         - "105" # Replace with your host's render GID from 'getent group render'
       volumes:
         - /opt/stratos/config:/config
         - /opt/stratos/cache:/cache
         - /mnt/media:/media:ro
   ```

3. **Start or restart the container:**
   ```bash
   docker compose up -d
   ```

---

### B. NVIDIA GPUs (NVENC / NVDEC / CUDA)

For dedicated NVIDIA graphics cards:

1. **Host prerequisites:**
   - Install the official NVIDIA proprietary Linux driver.
   - Install the **NVIDIA Container Toolkit** (`nvidia-container-toolkit`). Follow the official NVIDIA installation instructions for your Linux distribution, then configure and restart the Docker daemon:
     ```bash
     sudo nvidia-ctk runtime configure --runtime=docker
     sudo systemctl restart docker
     ```

2. **Configure `docker-compose.yml`:**
   Configure the container to request the NVIDIA runtime and specify video/compute capabilities:

   ```yaml
   services:
     stratos:
       image: stratos-sms:local
       container_name: stratos
       restart: unless-stopped
       ports:
         - "8790:8790"
         - "8096:8096"
       environment:
         - NVIDIA_VISIBLE_DEVICES=all
         - NVIDIA_DRIVER_CAPABILITIES=compute,video,utility
       deploy:
         resources:
           reservations:
             devices:
               - driver: nvidia
                 count: all
                 capabilities: [gpu]
       volumes:
         - /opt/stratos/config:/config
         - /opt/stratos/cache:/cache
         - /mnt/media:/media:ro
   ```

   *(Note: Alternatively, on standalone `docker run` commands, pass `--gpus all -e NVIDIA_DRIVER_CAPABILITIES=compute,video,utility`).*

---

## 3. Proxmox VE (Unprivileged LXC Container)

Running Stratos Media Server inside an unprivileged LXC container provides near-native performance
while maintaining container isolation. Because the container is unprivileged, UID/GID mapping must
be handled so user `1654` inside the container can read and write to `/dev/dri/renderD128`.

### Step 1: Verify host device nodes
On the Proxmox VE host shell, inspect the major and minor device numbers:
```bash
ls -l /dev/dri
```
Output will look similar to:
```text
crw-rw---- 1 root video  226,   0 Oct 20 10:00 card0
crw-rw---- 1 root render 226, 128 Oct 20 10:00 renderD128
```
Notice major number **226**, and minor numbers **0** and **128**.

### Step 2: Grant permissions on the Proxmox host
In unprivileged LXC, UID `0` inside the container maps to UID `100000` on the host, and UID `1654` maps to
host UID `101654`.

To ensure container user `101654` can access the render node, choose **one** of the following methods on the Proxmox host:

- **Method 1 (Udev rule - Recommended, persists across reboots):**
  Create `/etc/udev/rules.d/99-render.rules` on the Proxmox host:
  ```udev
  KERNEL=="renderD*", MODE="0666"
  ```
  Trigger the rule immediately:
  ```bash
  udevadm control --reload-rules && udevadm trigger
  ```

- **Method 2 (POSIX ACL on host):**
  Grant host user `101654` direct read/write access:
  ```bash
  setfacl -m u:101654:rw /dev/dri/renderD128
  ```

### Step 3: Add device passthrough to LXC configuration
Edit the container configuration file on the Proxmox host: `/etc/pve/lxc/<CT_ID>.conf`:

```text
# Allow container to access character devices with major number 226
lxc.cgroup2.devices.allow: c 226:0 rwm
lxc.cgroup2.devices.allow: c 226:128 rwm

# Bind-mount device nodes into the container
lxc.mount.entry: /dev/dri/card0 dev/dri/card0 none bind,optional,create=file 0 0
lxc.mount.entry: /dev/dri/renderD128 dev/dri/renderD128 none bind,optional,create=file 0 0
```

*(If running Docker inside this LXC container, ensure `features: nesting=1,keyctl=1` is also present in `<CT_ID>.conf`).*

### Step 4: Restart the container
Restart the container from the Proxmox web interface or CLI:
```bash
pct restart <CT_ID>
```

---

## 4. Unraid

Unraid's Docker manager allows passing GPU hardware acceleration directly using community plugins.

### A. Intel and AMD GPUs
1. Open the **Apps** tab in Unraid and install the appropriate plugin:
   - For Intel iGPU: **Intel-GPU-TOP**
   - For AMD GPU: **Radeon-TOP**
   *(These plugins ensure the required kernel modules like `i915` or `amdgpu` are loaded automatically on boot).*
2. Navigate to the **Docker** tab, click on the `stratos` container, and select **Edit**.
3. Scroll to the bottom and click **Add another Path, Port, Variable, Driver or Device**:
   - **Config Type:** `Device`
   - **Name:** `DRI Hardware Acceleration`
   - **Value:** `/dev/dri`
4. If running as user `1654`, in the **Extra Parameters** field (toggle "Advanced View" in the top right), add:
   ```text
   --group-add 107
   ```
   *(Check your Unraid render GID in terminal using `getent group render`).*
5. Click **Apply**.

### B. NVIDIA GPUs
1. Install the **Nvidia Driver** plugin from the Unraid **Apps** tab.
2. Under **Settings** → **Nvidia Driver**, note your GPU's UUID (e.g. `GPU-xxxxxxxx-xxxx-xxxx-xxxx-xxxxxxxxxxxx`).
3. Edit the `stratos` container:
   - In **Extra Parameters**, add:
     ```text
     --runtime=nvidia
     ```
   - Click **Add another Path, Port, Variable...** and add two Variables:
     - **Key:** `NVIDIA_VISIBLE_DEVICES`, **Value:** `<Your-GPU-UUID>` (or `all`)
     - **Key:** `NVIDIA_DRIVER_CAPABILITIES`, **Value:** `compute,video,utility`
4. Click **Apply**.

---

## 5. Synology NAS (DSM 7.2+ Container Manager)

Intel-based Synology DiskStation models featuring integrated Celeron or Core graphics (such as DS920+,
DS423+, DS220+, DS720+) support Intel QuickSync hardware transcoding.

> [!NOTE]
> Synology models powered by AMD Ryzen processors (such as DS923+, DS1522+) do not have an integrated
> GPU and cannot use hardware video transcoding.

### Step 1: Verify hardware presence over SSH
Connect to your Synology NAS via SSH and check if `/dev/dri` is present:
```bash
ls -la /dev/dri
```
If `/dev/dri` exists and contains `renderD128`, your NAS hardware supports VA-API / QSV.

### Step 2: Use Container Manager Projects (Docker Compose)
The Synology Container Manager GUI wizard does not expose a device mapping field for standalone containers.
However, **Container Manager Projects** (which use Docker Compose) fully support device mounts:

1. Open **Container Manager** on DSM.
2. Go to **Project** → Click **Create**.
3. Set path to `/docker/stratos` and use the following `docker-compose.yml`:

```yaml
services:
  stratos:
    image: stratos-sms:local # or published image
    container_name: stratos
    restart: unless-stopped
    ports:
      - "8790:8790"
      - "8096:8096"
    devices:
      - /dev/dri:/dev/dri
    volumes:
      - /volume1/docker/stratos/config:/config
      - /volume1/docker/stratos/cache:/cache
      - /volume1/video:/media:ro
```

### Step 3: DSM 7 permission persistence
DSM 7 resets permissions on `/dev/dri` upon reboot, making it inaccessible to non-root users.
To ensure persistent access for user `1654`:
1. Open DSM **Control Panel** → **Task Scheduler**.
2. Click **Create** → **Triggered Task** → **User-defined script**.
3. Set **Event** to **Boot-up**, and **User** to `root`.
4. In the **Task Settings** tab, enter the following script:
   ```bash
   chmod 666 /dev/dri/*
   ```
5. Click **OK**.

---

## 6. Verifying Hardware Transcoding

Once GPU passthrough is configured, verify that `jellyfin-ffmpeg` inside the container can initialize
the hardware device without errors.

Run an interactive command inside your running Stratos container:

### Intel / AMD (VA-API probe):
```bash
docker exec -it stratos /usr/lib/jellyfin-ffmpeg/ffmpeg -v verbose -init_hw_device vaapi=va:/dev/dri/renderD128
```
**Expected output:**
```text
[AVHWDeviceContext @ 0x...] Opened VA display via DRM device /dev/dri/renderD128.
[AVHWDeviceContext @ 0x...] Initialised VAAPI connection: version 1.x
```

### Intel QuickSync (QSV probe):
```bash
docker exec -it stratos /usr/lib/jellyfin-ffmpeg/ffmpeg -v verbose -init_hw_device vaapi=va:/dev/dri/renderD128 -init_hw_device qsv=qs@va
```
**Expected output:**
```text
[AVHWDeviceContext @ 0x...] Initialised oneVPL / QSV session...
```

### NVIDIA (CUDA / NVENC probe):
```bash
docker exec -it stratos /usr/lib/jellyfin-ffmpeg/ffmpeg -v verbose -init_hw_device cuda=cu
```
**Expected output:**
```text
[AVHWDeviceContext @ 0x...] Loaded libcuda.so.1
[AVHWDeviceContext @ 0x...] Created CUDA context ... on device 0: ...
```

When TRN-01 hardware detection runs on server startup, the detected hardware matrix is visible at
`GET /api/v1/system/transcoding` and in Server Manager (SSM) under **Transcoding**.

---

## 7. Troubleshooting and Common Issues

### 1. `Permission denied` opening `/dev/dri/renderD128`
- **Symptom:** FFmpeg logs show `Failed to initialise VAAPI connection: -1 (unknown libva error)` or `Permission denied`.
- **Cause:** User `1654` inside the container does not have permission to access `/dev/dri/renderD128`.
- **Solution:**
  1. Find the host GID of `render`: `getent group render | cut -d: -f3`.
  2. Add `group_add: ["<host-render-gid>"]` to your `docker-compose.yml`.
  3. If on Proxmox LXC, check host udev rule `/etc/udev/rules.d/99-render.rules` has `MODE="0666"`.

### 2. Low-power encoding (Intel QuickSync)
- On some older Intel generations (e.g. Jasper Lake / Apollo Lake), the Low Power Encoding (HuC) firmware
  must be loaded by the Linux kernel. If the host kernel has not enabled HuC, QSV hardware encode may fall back.
  Add `options i915 enable_guc=2` to `/etc/modprobe.d/i915.conf` on the host kernel if recommended by your distribution.

### 3. OpenCL tone mapping fails
- `jellyfin-ffmpeg` performs HDR-to-SDR tone mapping using OpenCL (`tonemap_opencl`) or native VA-API (`tonemap_vaapi`).
  For OpenCL on Intel, the `intel-opencl-icd` driver is bundled in the jellyfin-ffmpeg portable package; verify
  the render node is accessible so OpenCL can enumerate the compute device.

---

## 8. Verification Status & Unverified Items

Per project documentation standards, the following aspects were verified on actual systems or derived
from official upstream specifications:
- **Verified:** `jellyfin-ffmpeg` binary flags, `-init_hw_device` syntax, and driver configurations verified directly against portable release `8.1.3-1` (REL-07).
- **Verified:** Container user `app` (UID/GID 1654) and group permissions model.
- **Verified:** Docker compose device mapping syntax and Proxmox LXC cgroup2 device rules.
- **Unverified (Marked for owner hardware check):**
  - Synology DSM 7.2 task scheduler permission persistence across reboots was documented based on community consensus; physical DSM hardware was not tested in this environment.
  - Proxmox VE unprivileged LXC step-by-step instructions should be verified by the owner on a clean Proxmox node to confirm TRN-01 matrix detection on physical hardware.
