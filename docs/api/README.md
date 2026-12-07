# API reference

The server describes its native API (`/api/v1/...`, port 8790) as an OpenAPI 3.1 document. The document is
generated from the code, so it is always the one that matches the server you run. The Jellyfin-compatible API
(port 8096) is not in it; its route list is `COMPAT-ROUTES.md` in the Jellyfin-compat plugin folder.

## Get the document

Start the server (see the [README](../../README.md#build-and-run-the-server-from-a-fresh-clone)), then:

```bash
curl http://localhost:8790/openapi/v1.json -o openapi.json
```

## View it

- Start the server in the Development environment and open `http://localhost:8790/scalar`, a browsable UI.
  The UI is not served in other environments.
  ```bash
  ASPNETCORE_ENVIRONMENT=Development dotnet run --project src/sms/Stratos.MediaServer
  ```
- Or load `openapi.json` into any OpenAPI viewer or client generator.

Conventions (URLs, errors as Problem Details, pagination, milliseconds for durations) are in
[API conventions](api-conventions.md).

## Current routes

Generated from the document of a locally started server (commit `ca218fae`, `GET /openapi/v1.json`) with
[`list-routes.py`](list-routes.py), which takes the server's address as an optional argument:

```bash
python3 -I docs/api/list-routes.py http://localhost:8790
```

Every native endpoint declares a summary and a tag; a test fails when one does not
(`OpenApiDocument_NativeApiOperations_AllHaveSummaryAndTag`). Routes outside the document, such as `/health/ready`,
are not listed. Server administration (libraries, roots, accounts, invites, plugins, server settings, audit, jobs,
scanner settings, admin path, temporary blocks, health, diagnostics, items refresh) runs on a separate
admin port (8791 by default) that answers only on the home network (D-37), so it is not in this document
or this table. See [`admin-endpoints.md`](admin-endpoints.md) for documentation of these administrative endpoints.

Since the rename (D-36) there are no aliases: the former `/api/v1/users/...`, `/api/v1/auth/login` and `/api/v1/auth/logout`
paths answer 404. Use `/api/v1/accounts/me/...`, `/api/v1/auth/sign-in` and `/api/v1/auth/sign-out`.

| Method | Path | Summary | Response |
|--------|------|---------|----------|
| GET | `/api/v1/accounts/me` | Get the signed-in account | AccountDto |
| GET | `/api/v1/accounts/me/continue` | List what the profile is watching | MediaItemSummaryDto[] |
| GET | `/api/v1/accounts/me/home` | List the rows of the home screen | HomeRowDto[] |
| GET | `/api/v1/accounts/me/next-up` | List the episodes to watch next | MediaItemSummaryDto[] |
| POST | `/api/v1/accounts/me/played/{itemId}` | Mark an item as played | (no body) |
| DELETE | `/api/v1/accounts/me/played/{itemId}` | Mark an item as not played | (no body) |
| POST | `/api/v1/accounts/me/profiles` | Add a profile | ProfileDto |
| PUT | `/api/v1/accounts/me/profiles/{id}` | Change a profile | ProfileDto |
| DELETE | `/api/v1/accounts/me/profiles/{id}` | Remove a profile | (no body) |
| PUT | `/api/v1/accounts/me/profiles/{id}/pin` | Set a profile's PIN | (no body) |
| POST | `/api/v1/accounts/me/profiles/{id}/pin/unlock` | Unlock a profile's PIN | (no body) |
| POST | `/api/v1/accounts/me/progress` | Report playback progress | (no body) |
| GET | `/api/v1/accounts/me/progress/{itemId}` | Get the profile's progress for one item | UserItemDataDto |
| POST | `/api/v1/auth/device` | Start a device sign-in | DeviceSignInStartResponse |
| POST | `/api/v1/auth/device/approve` | Approve or refuse a waiting device | (no body) |
| POST | `/api/v1/auth/device/check` | Look at a waiting device | DeviceSignInPendingDto |
| POST | `/api/v1/auth/device/token` | Poll a device sign-in | TokenResponse |
| POST | `/api/v1/auth/password` | Change the password | (no body) |
| POST | `/api/v1/auth/profile` | Choose the profile | TokenResponse |
| POST | `/api/v1/auth/refresh` | Refresh the tokens | TokenResponse |
| POST | `/api/v1/auth/sign-in` | Sign in | TokenResponse |
| POST | `/api/v1/auth/sign-out` | Sign out | (no body) |
| PUT | `/api/v1/auth/start-profile` | Start in this profile on this device | StartProfileTokenResponse |
| DELETE | `/api/v1/auth/start-profile` | Stop starting in a profile on this device | (no body) |
| GET | `/api/v1/collections` | List collections | PagedResultOfCollectionDto |
| POST | `/api/v1/collections` | Make a collection | CollectionDetailDto |
| GET | `/api/v1/collections/{id}` | Get a collection with its titles | CollectionDetailDto |
| PUT | `/api/v1/collections/{id}` | Rename a collection | CollectionDetailDto |
| DELETE | `/api/v1/collections/{id}` | Delete a collection | (no body) |
| GET | `/api/v1/collections/{id}/image` | Get a collection's picture | (no body) |
| HEAD | `/api/v1/collections/{id}/image` | Get a collection's picture | (no body) |
| PUT | `/api/v1/collections/{id}/image` | Upload a collection's picture | ImageInfoDto |
| DELETE | `/api/v1/collections/{id}/image` | Remove a collection's picture | (no body) |
| POST | `/api/v1/collections/{id}/items` | Add titles to a collection | CollectionDetailDto |
| PUT | `/api/v1/collections/{id}/items/order` | Set the order of a collection's titles | CollectionDetailDto |
| DELETE | `/api/v1/collections/{id}/items/{itemId}` | Remove a title from a collection | (no body) |
| GET | `/api/v1/collections/{id}/play-queue` | What to play for a collection | CollectionPlayQueueDto |
| GET | `/api/v1/device-profiles` | List the built-in device profiles | DeviceProfileDto[] |
| GET | `/api/v1/device-profiles/{name}` | Get a built-in device profile | DeviceProfileDto |
| GET | `/api/v1/home-videos` | List home videos by folder | HomeVideoFolderDto[] |
| POST | `/api/v1/invites/redeem` | Redeem an invite | InviteRedeemedDto |
| GET | `/api/v1/items` | List items | PagedResultOfMediaItemSummaryDto |
| GET | `/api/v1/items/latest` | List the newest movies and episodes | MediaItemSummaryDto[] |
| GET | `/api/v1/items/{id}` | Get an item with its streams | MediaItemDetailDto |
| GET | `/api/v1/items/{id}/comic-progress` | Get the profile's reading progress for a comic issue | ComicReadingProgressDto |
| PUT | `/api/v1/items/{id}/comic-progress` | Save the profile's reading progress for a comic issue | ComicReadingProgressDto |
| GET | `/api/v1/items/{id}/ebook-progress` | Get the profile's reading position for an ebook | EbookReadingProgressDto |
| PUT | `/api/v1/items/{id}/ebook-progress` | Save the profile's reading position for an ebook | EbookReadingProgressDto |
| GET | `/api/v1/items/{id}/images` | List the images of an item | ImageInfoDto[] |
| GET | `/api/v1/items/{id}/images/{type}` | Get an image of an item | (no body) |
| HEAD | `/api/v1/items/{id}/images/{type}` | Get an image of an item | (no body) |
| GET | `/api/v1/items/{id}/pages` | List a comic issue's pages | ComicPageManifestDto |
| GET | `/api/v1/items/{id}/pages/{page}` | Get a comic page as WebP | (no body) |
| GET | `/api/v1/items/{id}/people/{ordinal}/image` | Get the picture of a person of an item | (no body) |
| HEAD | `/api/v1/items/{id}/people/{ordinal}/image` | Get the picture of a person of an item | (no body) |
| POST | `/api/v1/items/{id}/playback-info` | Ask how to play an item | PlaybackInfoResponse |
| GET | `/api/v1/items/{id}/stream` | Stream the original file (direct play) | (no body) |
| HEAD | `/api/v1/items/{id}/stream` | Stream the original file (direct play) | (no body) |
| GET | `/api/v1/items/{id}/stream/master.m3u8` | Master playlist of a remux or transcode | (no body) |
| GET | `/api/v1/items/{id}/stream/subtitles/{index}/main.m3u8` | Media playlist of one WebVTT subtitle track | (no body) |
| GET | `/api/v1/items/{id}/stream/{quality}/init.mp4` | Initialization segment (fMP4) | (no body) |
| GET | `/api/v1/items/{id}/stream/{quality}/main.m3u8` | Media playlist of a remux or transcode | (no body) |
| GET | `/api/v1/items/{id}/stream/{quality}/segment-{segment}.m4s` | One segment (fMP4) | (no body) |
| GET | `/api/v1/items/{id}/subtitles/{index}.{format}` | A subtitle track as WebVTT, SubRip, or ASS | (no body) |
| GET | `/api/v1/items/{id}/trickplay` | Get the scrub-preview layout of an item | TrickplayDto |
| GET | `/api/v1/items/{id}/trickplay/{index}.jpg` | Get a sprite sheet as JPEG | (no body) |
| HEAD | `/api/v1/items/{id}/trickplay/{index}.jpg` | Get a sprite sheet as JPEG | (no body) |
| GET | `/api/v1/items/{id}/trickplay/{index}.webp` | Get a sprite sheet as WebP | (no body) |
| HEAD | `/api/v1/items/{id}/trickplay/{index}.webp` | Get a sprite sheet as WebP | (no body) |
| GET | `/api/v1/libraries` | List libraries | LibraryDto[] |
| GET | `/api/v1/libraries/{id}` | Get a library | LibraryDto |
| GET | `/api/v1/libraries/{id}/items` | List the items of a library | PagedResultOfMediaItemSummaryDto |
| GET | `/api/v1/libraries/{id}/shares` | Get who a home-video library is shared with | LibrarySharesDto |
| PUT | `/api/v1/libraries/{id}/shares` | Share a home-video library with chosen accounts | LibrarySharesDto |
| GET | `/api/v1/music/albums` | List albums | PagedResultOfAlbumDto |
| GET | `/api/v1/music/albums/latest` | List the newest albums | AlbumDto[] |
| GET | `/api/v1/music/albums/{id}` | Get an album with its tracks | AlbumDetailDto |
| GET | `/api/v1/music/artists` | List artists | PagedResultOfArtistDto |
| GET | `/api/v1/music/artists/{id}` | Get an artist with their albums | ArtistDetailDto |
| GET | `/api/v1/music/genres` | List genres | GenreDto[] |
| GET | `/api/v1/music/playlists` | List the profile's playlists | PlaylistDto[] |
| POST | `/api/v1/music/playlists` | Create a playlist | PlaylistDto |
| GET | `/api/v1/music/playlists/{id}` | Get a playlist with its tracks | PlaylistDetailDto |
| PUT | `/api/v1/music/playlists/{id}` | Replace a playlist's name and tracks | PlaylistDetailDto |
| DELETE | `/api/v1/music/playlists/{id}` | Delete a playlist | (no body) |
| GET | `/api/v1/music/queue` | Get the profile's play queue | PlayQueueDto |
| PUT | `/api/v1/music/queue` | Save the profile's play queue | (no body) |
| GET | `/api/v1/music/tracks/recent` | List the tracks played last | TrackDto[] |
| GET | `/api/v1/music/tracks/{id}` | Get a track | TrackDto |
| GET | `/api/v1/music/tracks/{id}/lyrics` | Get a track's lyrics | LyricsDto |
| POST | `/api/v1/podcasts/discovery/search` | Search the admin-enabled podcast directory | PodcastDiscoveryResponse |
| GET | `/api/v1/search` | Search items by title | PagedResultOfMediaItemSummaryDto |
| DELETE | `/api/v1/sessions/{id}` | Stop a remux or transcode | (no body) |
| POST | `/api/v1/setup/admin` | Finish the first-run setup | SetupAdminResponse |
| GET | `/api/v1/setup/status` | Get the setup status | SetupStatusDto |
| GET | `/api/v1/system/capabilities` | List the server's capabilities | CapabilitiesDto |
| GET | `/api/v1/system/info` | Get server information | ServerInfoDto |
| GET | `/api/v1/system/status` | What the server is doing now | ServerStatusDto |