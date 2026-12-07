# How Stratos notices new files

Stratos scans a library by itself. You do not have to press "Scan" after copying a film into a folder.

| Where the files are | How a change is noticed | Safety-net scan |
|---|---|---|
| A folder on the server's own disk | The operating system tells Stratos (inotify on Linux). Changed folders are scanned about 10 seconds after the last change, and at most 2 minutes after the first one, even while a download keeps writing. | Every 24 hours |
| A network share (SMB) | The NAS is asked to say when something changes (SMB change notification). The same wait applies. | Every 6 hours, because a NAS does not always report changes made on its own disks |
| Anything that cannot be watched | Nothing | Every 6 hours |

A scan that was missed because the server was off is not lost: the time of the last full scan of each root is stored, so a server that restarts often still scans each root when its interval is over.

When a library is created, changed, or deleted, Stratos starts or stops watching its roots at once.

## Linux: "inotify watches"

On Linux every watched **folder** (not file) uses one *inotify watch*, and the system allows a limited number per user (`fs.inotify.max_user_watches`, often 8,192 on older systems). A very large library, or a machine that runs many other programs which watch folders, can use them all up. Stratos then cannot watch that root and scans it on a schedule instead. Depending on when the system refuses, the log shows

```
Root <id> of library <id> cannot be watched (storage.watchUnavailable); it is scanned on a schedule until it can.
```

(or the root is watched again and again with no result). Nothing is lost, new files just take longer to appear. To check and raise the limit:

```bash
cat /proc/sys/fs/inotify/max_user_watches
sudo sysctl fs.inotify.max_user_watches=524288
echo 'fs.inotify.max_user_watches=524288' | sudo tee /etc/sysctl.d/60-inotify.conf
```

In Docker the limit belongs to the host, not the container. Stratos tries again every few minutes, so a restart is not needed after raising the limit.

## Changes on a network mount

If a library folder is a network mount (NFS, or SMB mounted by the operating system), changes made from another computer are often **not** reported to the operating system at all. Prefer an SMB source (a "network share" root): Stratos then asks the NAS itself. The 24-hour scan covers a mount that stays silent.

---

## Related guides

- [File and folder naming guide](naming.md)
- [Connecting media on a NAS (SMB network shares)](media-on-a-nas.md)
