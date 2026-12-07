# API conventions

## REST API Design

### URL Structure

```
/api/v1/{resource}              — Collection
/api/v1/{resource}/{id}         — Single item
/api/v1/{resource}/{id}/{sub}   — Nested resource
```

### Examples

```
GET    /api/v1/libraries                    — List libraries
POST   /api/v1/libraries                    — Create library
GET    /api/v1/libraries/{id}               — Get library
PUT    /api/v1/libraries/{id}               — Update library
DELETE /api/v1/libraries/{id}               — Delete library
POST   /api/v1/libraries/{id}/scan          — Trigger scan (action)
GET    /api/v1/libraries/{id}/items         — Items in library

GET    /api/v1/items/{id}                   — Media item detail
GET    /api/v1/items/{id}/stream            — Start streaming
GET    /api/v1/items/{id}/images/{type}     — Cover/backdrop image

POST   /api/v1/auth/login                   — Authenticate
POST   /api/v1/auth/refresh                 — Refresh JWT
GET    /api/v1/users/me                     — Current user profile
GET    /api/v1/users/me/progress            — Playback progress
```

### HTTP Methods

| Method | Usage | Response |
|--------|-------|----------|
| GET | Read | 200 + body |
| POST | Create / Action | 201 + Location header / 200 |
| PUT | Full replace | 200 + body |
| PATCH | Partial update | 200 + body |
| DELETE | Remove | 204 No Content |

### Pagination

```json
GET /api/v1/items?page=1&pageSize=20&sort=title&order=asc

{
  "items": [...],
  "page": 1,
  "pageSize": 20,
  "totalItems": 1542,
  "totalPages": 78
}
```

- Default `pageSize`: 20
- Max `pageSize`: 100
- Sort field + order always explicit

### Filtering

```
GET /api/v1/items?type=Video&genre=Action&year=2025&rating.gte=7.0
```

- Filter by query parameters
- Range filters: `.gte`, `.lte`, `.gt`, `.lt`
- Multiple values: `genre=Action,Comedy` (OR)

### Error Responses

```json
{
  "type": "https://stratosmedia.eu/errors/not-found",
  "title": "Library not found",
  "status": 404,
  "detail": "No library exists with ID '550e8400-e29b-41d4-a716-446655440000'",
  "traceId": "00-abc123-def456-01"
}
```

Uses [RFC 9457 Problem Details](https://datatracker.ietf.org/doc/html/rfc9457) (successor of RFC 7807).
Domain `Result<T>` errors are mapped to Problem Details at the endpoint boundary.
A path that no route answers (any port, `/api/v1` included) gets one plain `404 Not Found` with the body `Not Found`, not Problem Details, so the server names nothing (SEC-08.1); a known route keeps Problem Details for its own errors, such as a missing item.

## Authentication

- **JWT Bearer tokens** — Ed25519 signed
- Access token in `Authorization: Bearer {token}` header
- Access token TTL: 15 minutes
- Refresh token TTL: 30 days (stored in HttpOnly cookie or SQLite on client)
- **Cookie mode (browser build at `/web`, AUTH-WEB-01):** a client that sends `X-Stratos-Client: web` on `/auth/sign-in`, `/auth/refresh` and `/auth/sign-out` gets the refresh token as the HttpOnly cookie `stratos_refresh` (`SameSite=Strict`, `Path=/api/v1/auth`) and not in the body; `/auth/refresh` then needs no body token. Without the header the cookie is never read; a cross-site request (`Sec-Fetch-Site` not `same-origin`, or a foreign `Origin`) is a 403. `/auth/sign-out` in this mode also works without a valid access token (it ends the sign-in the cookie names). Not on the administration port.
- **No custom auth headers** (unlike Jellyfin's `MediaBrowser` header). Exceptions: the marker header `X-Stratos-Client: web` of cookie mode above (it carries no credential), and the routes of the Jellyfin-compatibility plugin, which must accept Jellyfin's header and `api_key` forms (decision D-04); they never work on `/api/v1`.

## API Versioning

- URL path versioning: `/api/v1/`, `/api/v2/`
- Breaking changes = new version
- A **retired** version answers **410 Gone** with Problem Details `type` `https://stratosmedia.eu/errors/api-version-retired` and the `Sunset` and `Link` (successor) headers (PRAC-02)
- Old versions supported for 2 major releases minimum, marked **retired** with a fixed removal date and `Deprecation` / `Sunset` headers; breaking changes announced 1 month ahead (decision D-18; plugin contracts have a shorter window there)

## Capabilities (PRAC-01)

- `GET /api/v1/system/capabilities` (anonymous) returns `{ "capabilities": ["hls.fmp4", ...] }`: the names of the
  features this server has on, sorted. The names are constants in `Stratos.Sdk.Server.CapabilityNames`.
- **Clients check names, never versions.** A missing name means the feature is not there, whatever `version` says.
- A name never changes meaning; an incompatible change gets a new name (`hls.fmp4.v2`) next to the old one.
- Every configuration switch (an options class with a `bool …Enabled`) is classified in `CapabilitiesQuery.FeatureFlags`:
  its capability name, or `null` when clients cannot notice it. A test fails for an unclassified switch.

## Request / Response Conventions

- All request/response bodies are **JSON** (`application/json`)
- Property names: **camelCase** in JSON, PascalCase in C#
- Dates: **ISO 8601** (`2025-10-01T14:30:00Z`) — always UTC
- IDs: **UUIDv7** (`Guid.CreateVersion7()`) — never sequential integers
- Durations: **milliseconds** as `long` (not TimeSpan strings)
- Nullable fields: **omitted from response** when null (not `"field": null`)

## Streaming Endpoints

```
GET /api/v1/items/{id}/stream
  → Direct play: 200 + binary stream (video/mp4, audio/aac)
  → Transcode:   200 + HLS playlist (application/vnd.apple.mpegurl)

GET /api/v1/items/{id}/stream/master.m3u8
  → HLS master playlist with quality variants

GET /api/v1/items/{id}/stream/{quality}/segment-{n}.m4s
  → Individual HLS fMP4 segment
```

## WebSocket / SignalR Events

```
Hub: /hubs/stratos   — needs the same bearer token as /api/v1 with a chosen profile (401 without a token, 403 without a profile);
                       WebSocket clients may send it as ?access_token= (accepted for the hub path only).
                       Groups are fixed at connect. When an account's access changes (library access, a rating group's values or
                       members, a deleted profile or account) the server ends the account's open connections at once and the client
                       reconnects with the new access; a library made later reaches an open connection on reconnect;
                       the server closes a connection when its access token expires, so that is within 15 minutes.

Events (Server → Client):
  LibraryScanProgress   { libraryId, scanned, total, phase }   — to profiles that may see the library, and admins
  LibraryRootOffline    { libraryId, rootId, location, heldBack, missingCount, knownCount, occurredAt }   — server admins connected from the home network only (D-37)
  PlaybackSync          { itemId, positionMs, isPaused }
  ItemAdded             { item }
  ItemUpdated           { item }
  ItemRemoved           { itemId }
  JobProgress           { id, kind, itemId, priority, state, attempts, maxAttempts, error, progress, … }   — server admins connected from the home network only (TRK-01, D-37)

Events (Client → Server):
  ReportProgress        { itemId, positionMs }
  SetPlaybackState      { itemId, isPaused }
```

## Dapper Query Patterns

All SQL lives in a **database provider project** (`Stratos.Database.Postgres` and `Stratos.Database.Sqlite`, decision D-15). Every query and migration exists in both; PostgreSQL is the reference dialect. The interfaces are in `Stratos.Core` and stay free of database-specific types.

```csharp
/// <summary>
/// Repository pattern — thin wrapper over Dapper for testability.
/// </summary>
public sealed class MediaItemRepository(IDbConnectionFactory db) : IMediaItemRepository
{
    /// <summary>Gets a media item by its unique identifier.</summary>
    public async Task<MediaItem?> GetByIdAsync(Guid id, CancellationToken ct = default)
    {
        await using var conn = await db.CreateConnectionAsync(ct);
        return await conn.QuerySingleOrDefaultAsync<MediaItem>(
            "SELECT * FROM media_items WHERE id = @Id", new { Id = id });
    }
}
```

## DbUp Migration Naming

```
migrations/
├── 0001_create_libraries_table.sql
├── 0002_create_media_items_table.sql
├── 0003_create_users_table.sql
├── 0004_add_blurhash_to_media_items.sql
└── 0005_create_playback_progress_table.sql
```

- Sequential numbering: `NNNN_description.sql`
- **Forward-only** — never edit applied migrations, create new ones
- Each migration in a transaction
- Plugin migrations in separate folders: `migrations/plugins/video/0001_xxx.sql`
