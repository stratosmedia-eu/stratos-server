# Jellyfin compatibility

Target: **Jellyfin 12.4.0**, source commit `83d0d0e` (`JellyfinTarget`).

The automated replay suite covers Jellyfin for Tizen **1.1.0** and Moonfin for Android **2.6.0**.
These versions were observed on 2026-10-16; see `Routes/observed-routes.tsv` and the JFC plan notes.
The fixtures preserve the recorded route inventory. Browse prerequisites, item identifiers and request parameters
are reconstructed from JFC-R4, rather than represented as full packet captures. Credentials are generated at runtime.
No new device check was performed for JFC-06.

`tests/sms/Stratos.MediaServer.Tests/Plugins/JellyfinReplayTests.cs` replays each flow against the real SMS host.
The embedded official OpenAPI document is pinned to version 12.4.0:

- Source: https://api.jellyfin.org/openapi/stable/jellyfin-openapi-12.4.json
- SHA-256 (uncompressed): `02a6064916b7e08f1f1d8d7ffc1fb1c7623df0e378729fcd7fd353766868036e`
- Stored losslessly with gzip; offline tests verify its hash before checking responses.
- Shape validation checks references, inheritance, object/array/scalar types, required properties, enums and
  dictionary values. It is deliberately limited to these shape constraints, rather than a complete OpenAPI validator.
- Client-required fields have separate assertions because the OpenAPI makes many of them optional.

The SMS solution already runs this test project in CI. A wrong property-type regression is tested against the
validator itself. Existing compatibility tests cover streaming, progress, images, subtitles and visibility denial.
Database contract suites remain shared between SQLite and PostgreSQL; the replay host itself uses SQLite.

## Studio identifiers

`GET /Studios` lists the studio names carried by visible video items and includes each studio's visible title count.
Clients can pass those IDs in `StudioIds`, or names in `Studios`, on `GET /Items`. Any one of the selected studios can match a title.

A studio ID is the Jellyfin N-format GUID formed from the first 16 bytes of the SHA-256 digest of the UTF-8 string
`stratos-studio:` followed by the trimmed, invariant lowercase name. The GUID uses the byte order of .NET's
`Guid(ReadOnlySpan<byte>)` constructor. The ID is stable across profiles, servers and database providers.

Known gaps:

- Server administration through Jellyfin routes is outside the compatibility goal; it stays unavailable.
- `/socket` is not implemented; clients tolerate the missing WebSocket.
- The replay is a subset of observed routes, not a claim of complete support for either application.
- Live-TV, games, Moonfin-specific plugins and metadata editing are unsupported.
- For route-by-route implementation status, see `COMPAT-ROUTES.md`.
