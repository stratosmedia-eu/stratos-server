<!-- SPDX-License-Identifier: AGPL-3.0-only -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Server administration endpoints

This document describes the administrative endpoints of the native Stratos API (`/api/v1`).

## Administration listener and port isolation

Under Stratos architectural design (DECISIONS D-37, SEC-08):

- **Port isolation:** Administrative endpoints are mapped exclusively on the internal **administration listener** (default TCP port `8791`, configured via `AdminListener:Port`).
- **Network restriction:** The administration listener accepts requests only from the local home network and loopback interface. It is never exposed through standard remote tunnels or public reverse proxy rules.
- **Port behaviour:** Any attempt to reach an administrative route on the public media listener (default port `8790`) returns a standard `404 Not Found`. The public port reveals no indication that administrative endpoints exist.
- **Exclusion from public OpenAPI:** Per D-37, administrative endpoints are deliberately excluded from the public OpenAPI document (`/openapi/v1.json`, port `8790`). They are documented here for server administrators and Stratos Server Manager (SSM) developers.
- **Authentication & authorization:** All endpoints require an `Authorization: Bearer <token>` header for an account with the `ServerAdmin` role.
  - Missing or invalid tokens answer `401 Unauthorized` (RFC 9457 Problem Details).
  - Valid tokens lacking `ServerAdmin` permissions answer `403 Forbidden` (RFC 9457 Problem Details).
- **Privacy and security:** No endpoint accepts or returns raw IP addresses, passwords, tokens, encryption keys, or external service credentials.

---

## 1. Scanner trap settings

Scanner traps catch automated exploit scanners probing decoy paths (such as `/wp-admin` or `/phpmyadmin`) and temporarily block callers outside the local network.

### Read scanner trap settings

```http
GET /api/v1/system/scanner-settings HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `GET`
- **Path:** `/api/v1/system/scanner-settings`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:** None
- **Responses:**
  - `200 OK`: Returns current scanner trap configuration.
    ```json
    {
      "enabled": true,
      "blockDays": 3
    }
    ```
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

### Change scanner trap settings

```http
PUT /api/v1/system/scanner-settings HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
Content-Type: application/json

{
  "enabled": true,
  "blockDays": 3
}
```

- **Method:** `PUT`
- **Path:** `/api/v1/system/scanner-settings`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:**
  - `enabled` (boolean, required): Whether scanner traps and rate-limit blocks are active.
  - `blockDays` (integer, required): Duration of a block in days (`0` to `9999`). `0` indicates a block persists until manually cleared or server restart.
- **Responses:**
  - `200 OK`: Returns the updated configuration (`ScannerSettingsDto`).
  - `400 Bad Request`: Returned when a required field is missing (validation problem) or if `blockDays` is outside `0`–`9999` (`scannerSettings.blockDaysInvalid`).
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

---

## 2. Web admin path

Controls the secret URL path segment at which the administrative web interface is served.

### Get web admin path

```http
GET /api/v1/system/admin-path HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `GET`
- **Path:** `/api/v1/system/admin-path`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:** None
- **Responses:**
  - `200 OK`:
    ```json
    {
      "path": "admin"
    }
    ```
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

### Choose web admin path

```http
PUT /api/v1/system/admin-path HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
Content-Type: application/json

{
  "path": "my-secret-admin"
}
```

- **Method:** `PUT`
- **Path:** `/api/v1/system/admin-path`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:**
  - `path` (string, required): New path prefix. Must contain only letters, numbers, and dashes, and be at least 6 characters. Well-known and dictionary names (e.g., `admin`, `manage`, `control`, `portal`) are refused.
- **Responses:**
  - `200 OK`: Returns updated `AdminPathDto`. The previous path answers `404 Not Found` immediately.
  - `400 Bad Request`: Problem Details when path validation fails:
    - `adminPath.tooShort`: Path is less than 6 characters.
    - `adminPath.invalid`: Path contains invalid characters.
    - `adminPath.refused`: Path matches a forbidden common name.
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

---

## 3. Temporary scanner blocks

Manages active temporary restrictions placed on external callers that triggered a decoy scanner trap or exceeded login rate limits. Blocks are held in memory and expire either upon elapsed time or server restart.

### List temporary blocks

```http
GET /api/v1/system/blocks HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `GET`
- **Path:** `/api/v1/system/blocks`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:** None
- **Responses:**
  - `200 OK`: Returns an array of blocked entries. Contains pseudonymized identifiers and reasons; no IP addresses or client locations are returned.
    ```json
    [
      {
        "key": "3f8a0e1c2d",
        "reason": "trap:wp-admin",
        "blockedAt": "2026-10-25T18:00:00Z",
        "expiresAt": "2026-10-28T18:00:00Z"
      }
    ]
    ```
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

### Clear all blocks

```http
DELETE /api/v1/system/blocks HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `DELETE`
- **Path:** `/api/v1/system/blocks`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:** None
- **Responses:**
  - `204 No Content`: All active blocks cleared.
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

### Clear one block

```http
DELETE /api/v1/system/blocks/{id} HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `DELETE`
- **Path:** `/api/v1/system/blocks/{id}`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:** None
- **Responses:**
  - `204 No Content`: The specified block was removed.
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.
  - `404 Not Found`: Problem Details (`Block not found`).

---

## 4. Server health

Reports subsystem operational states, available disk capacity, and background job metrics.

### Get server health

```http
GET /api/v1/system/health HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `GET`
- **Path:** `/api/v1/system/health`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:** None
- **Responses:**
  - `200 OK`:
    ```json
    {
      "checks": [
        { "key": "database", "state": "healthy" },
        { "key": "migrations", "state": "healthy" },
        { "key": "ffmpeg", "state": "healthy" },
        { "key": "icu", "state": "healthy" },
        { "key": "storage", "state": "healthy" },
        { "key": "jobs", "state": "healthy" },
        { "key": "relay", "state": "notConfigured" }
      ],
      "runningJobs": 0,
      "queuedJobs": 0,
      "failedJobs": 0,
      "dataFreeBytes": 1073741824000,
      "cacheFreeBytes": 214748364800
    }
    ```
    - `state` values: `healthy`, `degraded`, `unhealthy`, `notConfigured`.
    - `dataFreeBytes` / `cacheFreeBytes`: Free storage space on respective volumes in bytes (null if unavailable).
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

---

## 5. Diagnostics bundle

Generates and streams an encrypted/sanitized diagnostic archive for troubleshooting.

### Download diagnostics bundle

```http
GET /api/v1/system/diagnostics HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `GET`
- **Path:** `/api/v1/system/diagnostics`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:** None
- **Responses:**
  - `200 OK`:
    - `Content-Type`: `application/zip`
    - `Content-Disposition`: `attachment; filename="stratos-diagnostics-YYYYMMDD-HHmmss.zip"`
    - Bundle contents: system summary, active configuration (with passwords, tokens, and hashes redacted), and recent log tails. Contains no media databases, watch history, or private credentials. The server never uploads this bundle automatically; it is downloaded directly by the administrator.
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

---

## 6. Item metadata refresh

Queues an existing media item for metadata and artwork re-inspection.

### Refresh item metadata

```http
POST /api/v1/items/{id}/refresh HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `POST`
- **Path:** `/api/v1/items/{id}/refresh`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Path parameters:**
  - `id` (UUIDv7 / GUID): The unique identifier of the item. For a series or season, refresh cascades down to child seasons and episodes.
- **Request body:** None
- **Responses:**
  - `202 Accepted`: Refresh operation queued. Runs asynchronously as part of the library scanner. Scan progress is broadcast via SignalR on `/hubs/stratos` (`LibraryScanProgress`).
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.
  - `404 Not Found`: Problem Details (`mediaItem.notFound`).

---

## 7. Status visibility settings

Inspects the visibility rules for the server status page.

### Get status visibility settings

```http
GET /api/v1/system/status/settings HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `GET`
- **Path:** `/api/v1/system/status/settings`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:** None
- **Responses:**
  - `200 OK`:
    ```json
    {
      "homeNetworkCountsEnabled": true,
      "remoteAccessEnabled": false
    }
    ```
    - `homeNetworkCountsEnabled` (boolean): Whether unauthenticated home network devices can view aggregate counts on `/status`.
    - `remoteAccessEnabled` (boolean): Whether `/status` is reachable outside the local home network.
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

---

## 8. Accounts administration

Manages accounts and household profiles across the server.

### List accounts

```http
GET /api/v1/accounts?page=1&pageSize=50 HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
```

- **Method:** `GET`
- **Path:** `/api/v1/accounts`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Query parameters:** `page` (default 1), `pageSize` (default 20, max 100)
- **Responses:**
  - `200 OK`: Returns paged list of accounts (`PagedResult<AccountDto>`).
  - `400 Bad Request`: Paging parameters invalid.
  - `401 Unauthorized`: Problem Details.
  - `403 Forbidden`: Problem Details.

### Create account

```http
POST /api/v1/accounts HTTP/1.1
Host: server:8791
Authorization: Bearer <token>
Content-Type: application/json

{
  "email": "user@example.test",
  "password": "passphrase",
  "profileName": "Primary",
  "isHousehold": true
}
```

- **Method:** `POST`
- **Path:** `/api/v1/accounts`
- **Listener:** Administration listener (`8791`)
- **Authorization:** `ServerAdmin`
- **Request body:** `CreateAccountRequest`
- **Responses:**
  - `201 Created`: Returns created account details (`AccountDto`).
  - `400 Bad Request`: Validation error.
  - `409 Conflict`: E-mail address already in use.

### Get an account

- **Method:** `GET`
- **Path:** `/api/v1/accounts/{id}`
- **Responses:** `200 OK` (`AccountDto`), `404 Not Found`.

### Change account settings

- **Method:** `PUT`
- **Path:** `/api/v1/accounts/{id}`
- **Request body:** `UpdateAccountRequest` (`isHousehold`, `maxConcurrentStreams`, `ratingCountry`, `allowsRemoteSignIn`)
- **Responses:** `200 OK` (`AccountDto`), `400 Bad Request`, `404 Not Found`.

### Set library access

- **Method:** `PUT`
- **Path:** `/api/v1/accounts/{id}/libraries`
- **Request body:** `SetLibraryAccessRequest` (`allLibraries`, `libraryIds`)
- **Responses:** `200 OK` (`AccountDto`), `400 Bad Request`, `404 Not Found`.

### Delete account

- **Method:** `DELETE`
- **Path:** `/api/v1/accounts/{id}`
- **Responses:** `204 No Content`, `404 Not Found`, `409 Conflict` (cannot delete the last admin account).

---

## 9. Invites administration

Manages invitations issued for new accounts.

### List invites

- **Method:** `GET`
- **Path:** `/api/v1/invites`
- **Query parameters:** `page`, `pageSize`
- **Responses:** `200 OK` (`PagedResult<InviteDto>`).

### Create invite

- **Method:** `POST`
- **Path:** `/api/v1/invites`
- **Request body:** `CreateInviteRequest` (`isHousehold`, `libraryIds`, `maxConcurrentStreams`, `allowsRemoteSignIn`, `expiresInHours`, `note`)
- **Responses:** `201 Created` (`InviteCreatedDto` containing one-time secret code and URL link).

### Get invite

- **Method:** `GET`
- **Path:** `/api/v1/invites/{id}`
- **Responses:** `200 OK` (`InviteDto`), `404 Not Found`.

### Revoke invite

- **Method:** `DELETE`
- **Path:** `/api/v1/invites/{id}`
- **Responses:** `204 No Content`, `404 Not Found`, `409 Conflict` (cannot revoke an already redeemed invite).

---

## 10. Library administration

Manages media libraries, storage roots, scans, and batch analyses.

### Create library

- **Method:** `POST`
- **Path:** `/api/v1/libraries`
- **Request body:** `CreateLibraryRequest` (`name`, `mediaType`, `roots`, `content`)
- **Responses:** `201 Created` (`LibraryDto`), `400 Bad Request`, `422 Unprocessable Entity`.

### Update library

- **Method:** `PUT`
- **Path:** `/api/v1/libraries/{id}`
- **Request body:** `UpdateLibraryRequest` (`name`, `roots`, `confirmItemRemoval`)
- **Responses:** `200 OK` (`LibraryDto`), `409 Conflict`.

### Delete library

- **Method:** `DELETE`
- **Path:** `/api/v1/libraries/{id}`
- **Responses:** `204 No Content`, `404 Not Found`.

### Start library scan

- **Method:** `POST`
- **Path:** `/api/v1/libraries/{id}/scan`
- **Request body:** Optional `StartScanRequest` (`mode`: `incremental` or `full`, `acceptMissing`: boolean)
- **Responses:** `202 Accepted` (`ScanStatusDto`), `409 Conflict` (scan already running).

### Get scan status

- **Method:** `GET`
- **Path:** `/api/v1/libraries/{id}/scan`
- **Responses:** `200 OK` (`ScanStatusDto`), `404 Not Found`.

### Analyse library

- **Method:** `POST`
- **Path:** `/api/v1/libraries/{id}/analyse`
- **Request body:** Optional `AnalyseLibraryRequest` (`kinds`: `trickplay`, `fingerprints`, `loudness`)
- **Responses:** `202 Accepted` (`AnalyseLibraryResponse`), `400 Bad Request`, `409 Conflict`.

### Get collection switches

- **Method:** `GET`
- **Path:** `/api/v1/libraries/{id}/collection-settings`
- **Responses:** `200 OK` (`LibraryCollectionSettingsDto`), `404 Not Found`.

### Set collection switches

- **Method:** `PUT`
- **Path:** `/api/v1/libraries/{id}/collection-settings`
- **Request body:** `LibraryCollectionSettingsDto` (`automatic`, `minTitles`, `collapse`)
- **Responses:** `200 OK` (`LibraryCollectionSettingsDto`), `400 Bad Request`, `404 Not Found`.

---

## 11. Background jobs

Monitors asynchronous server jobs (scans, transcodes, analyses, backfills).

### List background jobs

- **Method:** `GET`
- **Path:** `/api/v1/system/jobs`
- **Query parameters:** `state` (`queued`, `running`, `succeeded`, `failed`), `page`, `pageSize`
- **Responses:** `200 OK` (`PagedResult<BackgroundJobDto>`).

---

## 12. Outside services and metadata providers

Inspects outbound network connections and configures external metadata credentials.

### List outside services

- **Method:** `GET`
- **Path:** `/api/v1/system/outside-services`
- **Responses:** `200 OK` (`OutsideServiceDto[]`).

### Get TMDb key status

- **Method:** `GET`
- **Path:** `/api/v1/system/metadata-providers/tmdb`
- **Responses:** `200 OK` (`MetadataProviderKeyDto` with status and source; raw keys are never returned).

### Set TMDb key

- **Method:** `PUT`
- **Path:** `/api/v1/system/metadata-providers/tmdb`
- **Request body:** `SetMetadataProviderKeyRequest` (`apiKey`)
- **Responses:** `200 OK` (`MetadataProviderKeyDto`), `422 Unprocessable Entity` (key refused by upstream verification).

### Remove stored TMDb key

- **Method:** `DELETE`
- **Path:** `/api/v1/system/metadata-providers/tmdb`
- **Responses:** `204 No Content`.

---

## 13. Content ratings

Identifies unrated media and triggers background metadata backfills.

### List unrated items

- **Method:** `GET`
- **Path:** `/api/v1/system/ratings/unrated`
- **Query parameters:** `page`, `pageSize`
- **Responses:** `200 OK` (`PagedResult<UnratedItem>`).

### Enqueue ratings backfill

- **Method:** `POST`
- **Path:** `/api/v1/system/ratings/backfill`
- **Responses:** `202 Accepted`.

---

## 14. Remote administration

Toggles administrator access across non-local network routes.

### Get remote administration status

- **Method:** `GET`
- **Path:** `/api/v1/system/remote-admin`
- **Responses:** `200 OK` (`RemoteAdminDto`).

### Set remote administration status

- **Method:** `PUT`
- **Path:** `/api/v1/system/remote-admin`
- **Request body:** `SetRemoteAdminRequest` (`enabled`)
- **Responses:** `200 OK` (`RemoteAdminDto`).

---

## 15. Storage testing and directory browsing

Validates storage locations and allows directory picking when adding library roots.

### Test storage location

- **Method:** `POST`
- **Path:** `/api/v1/system/storage/test`
- **Request body:** `StorageTestRequest` (`kind`, `location`)
- **Responses:** `200 OK` (`StorageTestResponse`).

### List server directories

- **Method:** `GET`
- **Path:** `/api/v1/system/directories`
- **Query parameters:** `path` (optional, empty for top-level roots)
- **Responses:** `200 OK` (`DirectoryListingDto`), `404 Not Found`.

---

## 16. Plugins

Inspects server plugins and runtime statuses.

### List plugins

- **Method:** `GET`
- **Path:** `/api/v1/plugins`
- **Responses:** `200 OK` (`PluginDto[]`).

---

## 17. Summary of administrative routes

| Method | Path | Listener Port | Summary | Request Body | Response |
|---|---|---|---|---|---|
| `GET` | `/api/v1/accounts` | `8791` | List accounts | *(none)* | `PagedResult<AccountDto>` |
| `POST` | `/api/v1/accounts` | `8791` | Create an account | `CreateAccountRequest` | `AccountDto` |
| `GET` | `/api/v1/accounts/{id}` | `8791` | Get an account | *(none)* | `AccountDto` |
| `PUT` | `/api/v1/accounts/{id}` | `8791` | Change an account's limits | `UpdateAccountRequest` | `AccountDto` |
| `DELETE` | `/api/v1/accounts/{id}` | `8791` | Delete an account | *(none)* | *(no body, 204)* |
| `PUT` | `/api/v1/accounts/{id}/libraries` | `8791` | Set an account's libraries | `SetLibraryAccessRequest` | `AccountDto` |
| `GET` | `/api/v1/invites` | `8791` | List invites | *(none)* | `PagedResult<InviteDto>` |
| `POST` | `/api/v1/invites` | `8791` | Make an invite | `CreateInviteRequest` | `InviteCreatedDto` |
| `GET` | `/api/v1/invites/{id}` | `8791` | Get an invite | *(none)* | `InviteDto` |
| `DELETE` | `/api/v1/invites/{id}` | `8791` | Withdraw an invite | *(none)* | *(no body, 204)* |
| `POST` | `/api/v1/libraries` | `8791` | Create a library | `CreateLibraryRequest` | `LibraryDto` |
| `PUT` | `/api/v1/libraries/{id}` | `8791` | Rename a library and replace its roots | `UpdateLibraryRequest` | `LibraryDto` |
| `DELETE` | `/api/v1/libraries/{id}` | `8791` | Delete a library | *(none)* | *(no body, 204)* |
| `POST` | `/api/v1/libraries/{id}/scan` | `8791` | Scan a library | `StartScanRequest` | `ScanStatusDto` |
| `GET` | `/api/v1/libraries/{id}/scan` | `8791` | Get the scan status of a library | *(none)* | `ScanStatusDto` |
| `POST` | `/api/v1/libraries/{id}/analyse` | `8791` | Analyse a library | `AnalyseLibraryRequest` | `AnalyseLibraryResponse` |
| `GET` | `/api/v1/libraries/{id}/collection-settings` | `8791` | Get the collection switches of a library | *(none)* | `LibraryCollectionSettingsDto` |
| `PUT` | `/api/v1/libraries/{id}/collection-settings` | `8791` | Set the collection switches of a library | `LibraryCollectionSettingsDto` | `LibraryCollectionSettingsDto` |
| `POST` | `/api/v1/items/{id}/refresh` | `8791` | Refresh the metadata of an item | *(none)* | *(no body, 202)* |
| `GET` | `/api/v1/plugins` | `8791` | List plugins | *(none)* | `PluginDto[]` |
| `GET` | `/api/v1/system/admin-path` | `8791` | Get the path of the web admin | *(none)* | `AdminPathDto` |
| `PUT` | `/api/v1/system/admin-path` | `8791` | Choose the path of the web admin | `SetAdminPathRequest` | `AdminPathDto` |
| `GET` | `/api/v1/system/blocks` | `8791` | List the temporary blocks | *(none)* | `ScannerBlockDto[]` |
| `DELETE` | `/api/v1/system/blocks` | `8791` | Clear every block | *(none)* | *(no body, 204)* |
| `DELETE` | `/api/v1/system/blocks/{id}` | `8791` | Clear one block | *(none)* | *(no body, 204)* |
| `GET` | `/api/v1/system/diagnostics` | `8791` | Download the diagnostics bundle | *(none)* | `application/zip` |
| `GET` | `/api/v1/system/directories` | `8791` | List the server's folders | *(none)* | `DirectoryListingDto` |
| `GET` | `/api/v1/system/health` | `8791` | How well the server is doing | *(none)* | `ServerHealthDto` |
| `GET` | `/api/v1/system/jobs` | `8791` | List background jobs | *(none)* | `PagedResult<BackgroundJobDto>` |
| `GET` | `/api/v1/system/metadata-providers/tmdb` | `8791` | Get the TMDb key settings | *(none)* | `MetadataProviderKeyDto` |
| `PUT` | `/api/v1/system/metadata-providers/tmdb` | `8791` | Set the TMDb key | `SetMetadataProviderKeyRequest` | `MetadataProviderKeyDto` |
| `DELETE` | `/api/v1/system/metadata-providers/tmdb` | `8791` | Remove the stored TMDb key | *(none)* | *(no body, 204)* |
| `GET` | `/api/v1/system/outside-services` | `8791` | List the outside services | *(none)* | `OutsideServiceDto[]` |
| `GET` | `/api/v1/system/ratings/unrated` | `8791` | List items without a usable content rating | *(none)* | `PagedResult<UnratedItem>` |
| `POST` | `/api/v1/system/ratings/backfill` | `8791` | Refresh metadata for unrated items | *(none)* | *(no body, 202)* |
| `GET` | `/api/v1/system/remote-admin` | `8791` | Get the remote administration switch | *(none)* | `RemoteAdminDto` |
| `PUT` | `/api/v1/system/remote-admin` | `8791` | Switch remote administration | `SetRemoteAdminRequest` | `RemoteAdminDto` |
| `GET` | `/api/v1/system/scanner-settings` | `8791` | Read the scanner trap settings | *(none)* | `ScannerSettingsDto` |
| `PUT` | `/api/v1/system/scanner-settings` | `8791` | Change the scanner trap settings | `SetScannerSettingsRequest` | `ScannerSettingsDto` |
| `GET` | `/api/v1/system/status/settings` | `8791` | Get the status visibility switches | *(none)* | `StatusSettingsDto` |
| `POST` | `/api/v1/system/storage/test` | `8791` | Test a storage connection | `StorageTestRequest` | `StorageTestResponse` |
