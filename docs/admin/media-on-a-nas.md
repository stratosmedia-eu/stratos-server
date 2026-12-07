# Media on a NAS: network share, local path, or host mount

Your films, shows and music often sit on a NAS (a network storage box). Stratos can read them in three ways.
This page explains each one, when to use it, and what to check. Use placeholders such as `nas-address` in
your own notes; the examples below are not real addresses.

## The three ways

| Way | What you enter in Stratos | Who connects to the files | Best for |
|-----|---------------------------|---------------------------|----------|
| **Network share (SMB)** | The share address, for example `smb://nas-address/media/movies`, and a user name and password (or none, for a share that allows guests) | Stratos itself, over the network | A NAS on your network, and Stratos on another machine, a VM, a container, or a Raspberry Pi. Nothing has to be mounted. |
| **Local path** | A folder on the machine Stratos runs on, for example `/srv/media/movies` | Stratos, from the local disk | Files that are already on the Stratos machine, or on a disk attached to it. |
| **Host mount** | A local path that is a folder the operating system has mounted from a NAS (an NFS mount, or an SMB share mounted with `mount`, `fstab` or the NAS's own tools) | The operating system, through the local path | Only when a share cannot be used as a network share. Read the warnings below first. |

The rule behind this (DECISIONS D-11): a library root is a **storage source**. A network share is the easy path,
and a local path or a host mount keeps working as before. You can mix kinds in one library, and you can move a
root to another kind later without losing its items.

> **Status:** the server can read network shares and test them (`POST /api/v1/system/storage/test`). Stratos Server
> Manager has a "Network share" choice in the setup wizard and the library editor, with a test button (NSRC-07). A
> share that needs a user name and password can be tested there, but the manager cannot save the login yet
> (SSMAPI-05); until then such a share is set up through the API. Guest shares work from the manager today.

## Decision table

| Your situation | Use |
|----------------|-----|
| The NAS offers an SMB share (Synology, QNAP, Unraid, TrueNAS, a Windows PC, and most others do) | **Network share** |
| The NAS offers only NFS, or the share must be mounted for other programs too | **Host mount**, and read the "Host mounts" section |
| Stratos and the files are on the same machine | **Local path** |
| Stratos runs in a container and the files are on the host | **Local path** (the folder must be bind-mounted into the container), or a **network share** if the NAS is reachable from the container |
| The NAS is off at times, or it starts after Stratos | **Network share**: Stratos marks the library offline and keeps the items (see below) |
| You want to use a DNS name, such as `nas.local` | Use the **IP address** or a DNS name your Stratos machine can resolve. See "Addresses" |
| The share allows Kerberos only and no NTLM | Not possible yet (see "Limits") |
| The share is SMB1 only | Not possible. Stratos speaks SMB2 and SMB3 only; enable SMB2 or SMB3 on the NAS |

## Network share

- **Protocol:** SMB2 and SMB3. SMB1 is refused on purpose: it is old and insecure.
- **Address:** `smb://host/share/folder`. The host is an IP address or a DNS name. The folder is optional; leave it
  out to use the whole share. A port other than 445 can be written as `smb://host:port/share/folder`.
- **Credentials:** a user name and password for the share. A share that allows guest access needs neither. Stratos
  logs on as guest in that case. Credentials are stored encrypted in the data directory
  (`storage-credentials/`, see [server-identity.md](server-identity.md)). They are never shown again, never written
  to the log, and never put into a URL.
- **Read-only is enough.** Stratos only reads library files. Give its account read access, not write access.
- **Wrong password:** Stratos waits before it tries again (2 seconds, doubling up to 60 seconds). A typo
  therefore does not lock the account on the NAS quickly. For a while after a failed logon, calls return the same error
  without contacting the NAS.
- **Test first.** The test (`POST /api/v1/system/storage/test`, and the test button in Server Manager) connects, checks the logon and
  the folder, and says what it found. A location it cannot reach comes back with `reachable: false` and a reason.

### What happens when the NAS is unavailable

- If the NAS cannot be reached, or refuses the logon, or the folder is missing on a reachable share, the library
  root is **offline**. Stratos keeps the items, shows them as unavailable, and retries with a growing pause.
- Stratos does **not** treat an unreachable share as empty, so a NAS that is off does not delete your library.
- A renamed or moved folder on the share also shows as offline, so a changed path cannot look like an empty
  library.
- When the NAS comes back, the items return without a rescan.

### How new files are noticed

Stratos asks the NAS to report changes (SMB change notification). If the NAS does not support this, Stratos
scans the share every 6 hours. See [library-watching.md](library-watching.md) for the details.

## Local path

- Use a folder on the Stratos machine's own disk. Stratos watches it with the operating system's file-change
  notices (on Linux, inotify) and scans it every 24 hours as a safety net.
- Keep the data directory on a local disk too. Network shares and FAT or exFAT volumes have no permission
  modes (see [server-identity.md](server-identity.md)).
- In a container, the folder must be **mounted into the container** by the container runtime (for example a
  Docker volume or bind mount). Stratos then sees a local path. The host folder itself is not a network share.

## Host mount

A host mount is a folder that the operating system shows as local, but whose files are on a NAS. Stratos cannot
tell that it is a network mount, so these limits apply:

- **Changes from other computers are often not reported.** Stratos relies on the operating system, which does not
  always learn about changes made on the NAS. New files may appear only at the 24-hour scan.
- **A stale mount looks like an empty folder** when the NAS is off. Stratos then sees no files. A network share avoids
  this, because Stratos reports the NAS as offline instead.
- **Mount order matters.** The mount must exist before Stratos starts. If the NAS boots after the Stratos machine,
  the folder is empty until the mount succeeds.
- **Permissions can differ** in unprivileged containers and LXCs. Check that the Stratos user can read the files.

If you must use a host mount, mount the share read-only, put the mount in `fstab` with `_netdev` (or your
system's equivalent), and check the library after each reboot of the NAS.

## Addresses

- Use the **IP address** of the NAS, or a DNS name that the Stratos machine resolves through its normal DNS.
- A name such as `nas.local` depends on mDNS (Bonjour, Avahi). A plain container has no mDNS, so it cannot resolve
  such a name. Use the IP address in that case.
- Give the NAS a fixed address (a DHCP reservation) so that the library does not break when the router changes it.

## Limits

- **NTLM logon only.** A share that accepts only Kerberos (common in Windows domains that turn NTLM off) cannot
  be reached yet.
- **Unknown users may log on as guest.** Some NAS systems map an unknown user name to guest access. Stratos then
  logs on as guest, and the test reports the share as reachable even though the user name was wrong. Check the
  user name against the NAS's own user list.
- **No NFS** as a network share. NFS is a host mount for now.
- **Playback of a network share** goes through Stratos: Stratos reads the file from the share and serves it to the
  player. Players do not connect to the NAS directly.

## Checklist

1. Create a read-only user on the NAS for Stratos, or use the share's guest access.
2. Note the NAS address and the share name. Use the IP address unless you know the DNS name works from the
   Stratos machine.
3. Test the address and credentials before you save the library.
4. Add the library. Check that items appear, and that a new file appears within a few minutes.
5. Restart the NAS (or disconnect its network) once, and check that the library shows offline and then recovers,
   with no items lost.
