# Server identity and its key

Every Stratos Media Server has an identity: a stable ID and an Ed25519 key pair. Clients remember the
public key, and the server signs its access tokens with the private key. The identity is created on the
first start and never changes afterwards.

## Where it is stored

| Path in the data directory | What it is | Secret? |
|----------------------------|------------|---------|
| `identity/server.id` | The server ID (plain text) | No |
| `identity/server.key` | The private key, encrypted with ASP.NET Core Data Protection | Yes |
| `keys/` | The Data Protection key ring that `server.key` and the storage credentials are encrypted with | **Yes** |
| `storage-credentials/` | The user names and passwords of network shares (library roots on SMB), one encrypted file each | Yes |

The public key is shown by `GET /api/v1/system/info` and written to the log at start-up. The private key
is never logged and cannot be read out through the API.

## What the encryption does and does not protect

`server.key` cannot be read without the key ring in `keys/`. That protects a copy of the `identity` folder
on its own (a partial backup, a file sent by mistake). It does **not** protect against someone who can read
the whole data directory, because the key ring is stored next to it without a further layer of encryption.
On Linux nothing in the system offers that layer by default, so the protection is the file permissions.

## Protecting it on Linux

- Run the server as its own account (for example `stratos`), not as `root` and not as your login account.
- Let that account own the data directory. The server creates `identity/` and `keys/` with mode `0700` and
  `server.key` with mode `0600`, and tightens them at every start if they are wider. Do not loosen them.
- Check it:

  ```bash
  ls -ld /var/lib/stratos/identity /var/lib/stratos/keys
  ```

  Both lines must start with `drwx------`.
- Keep the data directory on a local file system. Network shares and FAT/exFAT volumes have no permission
  modes; the server logs a warning when it cannot restrict a folder.
- In Docker, mount the data directory as a volume that only the container's user can read
  (`--user` plus a host folder owned by that user), and do not mount it into other containers.
- Encrypt backups of the data directory. A backup holds the private key and the key ring together.

## Backup and restore

Back up `identity/` and `keys/` **together**. One without the other cannot be used.

`storage-credentials/` belongs in the same backup: its files also need `keys/`. If they are lost or cannot
be decrypted, the server logs an error that names the reference, the affected library roots show as
unreachable, and no media is removed from the library. Enter the share's user name and password again.

## When the server does not start

The server never replaces an identity it cannot read. It stops with one line that names the file:

| Message | Cause | What to do |
|---------|-------|------------|
| `… server.key cannot be decrypted …` | The file is damaged, or `keys/` is missing or from another server | Restore `identity/` and `keys/` from the same backup |
| `… identity is incomplete …` / `… identifier … is not readable` | `server.id` is missing or damaged | Restore `identity/` from a backup |

If there is no backup, delete the whole `identity` folder. The server then creates a **new identity** at
the next start: every client has to be connected again, and everyone has to sign in again.

A data directory from a version before the server had keys contains only `server.id`. The server keeps that
ID, creates the key, and logs a warning once.
