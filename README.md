<p align="center"><img src=".github/assets/stratos-banner.png" alt="Stratos Media Platform" width="900"></p>

# Stratos Media Server

A self-hosted media server for six kinds of media in one place: **films and TV, music, audiobooks,
podcasts, ebooks and comics**. A modern alternative to Jellyfin and Plex.

- **Headless server:** scanning, metadata, transcoding (FFmpeg), streaming (HLS), accounts and profiles,
  a documented REST API.
- **Jellyfin-compatible API:** existing Jellyfin apps can use it while our own apps grow.
- **Your data stays home:** SQLite (no setup) or PostgreSQL; no ads, no tracking, no third-party
  analytics. The server contacts only the outside services its admin switches on.
- **Plugins:** each media type is a built-in plugin; third-party plugins run out of process.

> **Status: early development.** Not ready for general use yet. Follow the releases for the first
> public pre-release.

## Build and test

Requires the .NET SDK named in `global.json`.

```bash
dotnet build Stratos.Sms.slnx
dotnet test --solution Stratos.Sms.slnx
```

PostgreSQL and network-share tests need Docker (Testcontainers); without it they are skipped with a message.
Run it in Docker with the `Dockerfile` and `docker-compose.yml` in this repository, or on Kubernetes with
the Helm chart in `deploy/helm`. Admin documentation is in [docs/admin](docs/admin), the API in [docs/api](docs/api).

## The Stratos family

| Repository | What |
|---|---|
| **stratos-server** | this server, its built-in plugins, the SDK and the plugin interfaces |
| [stratos-client](https://github.com/stratosmedia-eu/stratos-client) | Stratos Player and Stratos Server Manager (Flutter) |
| [stratos-tv](https://github.com/stratosmedia-eu/stratos-tv) | Stratos for Samsung Tizen and LG webOS |
| [stratos-relay](https://github.com/stratosmedia-eu/stratos-relay) | the optional, federated relay |

## Licence

The server and its built-in plugins are **AGPL-3.0-only**; `Stratos.Sdk` and the plugin interfaces are
**MIT**, so anyone can build clients and plugins. Code adapted from Jellyfin and other projects keeps its
original notice and is listed in [UPSTREAM.md](UPSTREAM.md). See [LICENSE.md](LICENSE.md) and
[THIRD-PARTY-NOTICES.md](THIRD-PARTY-NOTICES.md). "Stratos" and its logo are covered by [TRADEMARK.md](TRADEMARK.md).
