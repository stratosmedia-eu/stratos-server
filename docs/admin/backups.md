<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Backing up and restoring Stratos

Stratos includes a built-in, encrypted backup and restore tool directly in the server binary (`Stratos.MediaServer.dll`).
This guide explains what is inside a backup, how encryption protects it, how to create and restore backups, and the strict passphrase rule.

---

## 1. Backups are always encrypted (D-41)

Because a backup contains your server's private identity key, cryptographic key ring, and stored credentials, **every backup is always encrypted**. There is no unencrypted backup option.

- **Argon2id key derivation:** The passphrase you provide is processed with Argon2id using the server's cryptographic parameters.
- **ChaCha20-Poly1305 encryption:** The archive is sealed in authenticated 64 KiB chunks with ChaCha20-Poly1305 AEAD. Any tampering with headers or contents causes decryption to fail.
- **The passphrase rule (Lost passphrase = lost backup):** The passphrase is never stored on the server, in settings, or in logs. If you lose your passphrase, nobody can open or recover the backup. Always store your passphrase in a secure password manager.

---

## 2. What is inside a backup

A backup packages everything needed to restore your server to full operation onto a clean machine:

| Item | Contained data | Why it is included |
|---|---|---|
| `database/stratos.db` | SQLite database snapshot | Libraries, users, permissions, playlists, and watch history |
| `data/identity/server.key` | Server private key | Server identity so clients recognize the restored server without re-pairing |
| `data/identity/server.id` | Server public ID | Unique server identifier |
| `data/keys/` | ASP.NET Core Data Protection keys | Unlocks `server.key` and encrypted storage credentials |
| `data/storage-credentials/` | Network share credentials | Saved passwords for SMB and remote network storage |
| `manifest.json` | Archive manifest | Format version, creation timestamp, and database engine type |

### What is excluded
- **Transcoding and image caches (`/cache`):** Temporary transcoded video segments and image cache files are left out. They regenerate automatically.
- **Log files (`/logs`):** Historical logs are excluded.
- **Existing backups (`/config/backups`):** Previous `.sbk` files are never bundled into a new backup.

---

## 3. Creating a backup

You can create an encrypted backup using the server's command-line interface.

### In Docker / Container Manager

Run `backup create` inside your running container:

```bash
docker exec -it stratos dotnet Stratos.MediaServer.dll backup create
```

You will be prompted to enter and confirm your passphrase (minimum 8 characters).

To save the backup to a specific location:
```bash
docker exec -it stratos dotnet Stratos.MediaServer.dll backup create /config/backups/my-backup.sbk
```

### Non-interactive / Automated backups

To automate backups in a cron job or script without an interactive terminal, pipe the passphrase to `--passphrase-stdin`:

```bash
echo "YourStrongPassphraseHere" | docker exec -i stratos dotnet Stratos.MediaServer.dll backup create /config/backups/stratos-backup.sbk --passphrase-stdin
```

### On Windows / Native install

Run the command from your server directory:

```powershell
dotnet Stratos.MediaServer.dll backup create "C:\Stratos\Backups\stratos-backup.sbk"
```

The server creates a clean database snapshot while running, packages data files, and writes an encrypted `.sbk` archive.

> [!IMPORTANT]
> Keep your backup files on a different machine or secondary drive, not only on the server itself.

---

## 4. Restoring a backup

A restore is designed for disaster recovery or migrating to a new machine.

### Safety rule: fresh directory only

To prevent accidental data loss, `backup restore` **refuses to run if the destination directory already contains server data** (an existing database or server identity key).

To restore onto a fresh install or clean directory:

1. Stop any running Stratos container or service:
   ```bash
   docker compose down
   ```

2. Ensure the destination data directory (`/config` or `STRATOS_DATA_DIR`) is empty or freshly initialized without prior database files.

3. Run the restore command:
   ```bash
   docker exec -it stratos dotnet Stratos.MediaServer.dll backup restore /path/to/stratos-backup.sbk
   ```
   *(Or with `--passphrase-stdin` if scripting).*

4. The command verifies the archive header and checksums, decrypts the contents with your passphrase, extracts the database and data files with correct permissions (`0600`/`0700` on Linux), and exits with success.

5. Start the server:
   ```bash
   docker compose up -d
   ```
   The restored server starts with its original identity, accounts, libraries, and playback positions intact.

---

## 5. PostgreSQL considerations

For servers running with PostgreSQL instead of SQLite:
- Create a database dump with `pg_dump`:
  ```bash
  docker exec -t stratos-postgres pg_dump -U stratos -d stratos > stratos-db-backup.sql
  ```
- Back up the `/config` folder (containing `identity/` and `keys/`) alongside the SQL dump.
- Restore PostgreSQL using `psql`:
  ```bash
  docker exec -i stratos-postgres psql -U stratos -d stratos < stratos-db-backup.sql
  ```
