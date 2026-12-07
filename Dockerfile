# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
#
# The official Stratos Media Server (SMS) image (REL-01). Build it with scripts/docker-build.sh, which passes the
# version and the commit; a bare `docker build .` works too but then the source link (HOST-08) names only the repository.
#
#   admin   builds the Server Manager for the browser (WebAssembly), served by the server at /admin
#   web     builds the TV web client for the browser, served by the server at /web (Web:Enabled, D-44)
#   build   publishes the server
#   final   aspnet:10.0 + jellyfin-ffmpeg + fpcalc (separate programs, never linked) + the server + the admin app + the web client
#
# Volumes: /config (identity key, database, settings, logs) and /cache (transcodes, resized images).

# ---- Server Manager for the browser ---------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS admin
# The Server Manager project also targets Android, so the restore needs that workload's packs, though only the browser
# target is published.
# wasm-tools compiles native parts with Emscripten, which needs Python.
RUN apt-get update && apt-get install -y --no-install-recommends python3 && rm -rf /var/lib/apt/lists/* \
 && dotnet workload install wasm-tools android
WORKDIR /src
COPY . .
RUN bash scripts/ssm/publish-admin.sh /out/admin

# ---- TV web client for the browser (served at /web, D-44) -------------------------------------------------------------
FROM node:22-slim AS web
# Without a version (a bare docker build) the client reports 'dev'.
ARG STRATOS_VERSION=dev
ENV STRATOS_VERSION=${STRATOS_VERSION:-dev}
WORKDIR /src
COPY . .
RUN bash scripts/tvweb/publish-web.sh /out/web

# ---- Server ---------------------------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/sdk:10.0 AS build
# STRATOS_VERSION: the version to report (for example 0.1.0 for a tag, 0.1.0-alpha.0.7 otherwise); empty lets MinVer
# decide, which without a .git folder gives a placeholder. STRATOS_COMMIT: the commit the build is made from.
# STRATOS_SOURCE_DIRTY: "true" when the working tree had changes that are not in that commit.
ARG STRATOS_VERSION=
ARG STRATOS_COMMIT=
ARG STRATOS_SOURCE_DIRTY=false
WORKDIR /src
COPY . .
RUN dotnet publish src/sms/Stratos.MediaServer/Stratos.MediaServer.csproj -c Release -o /out/app --nologo \
      -p:StratosSourceDirty=${STRATOS_SOURCE_DIRTY} \
      ${STRATOS_VERSION:+-p:MinVerVersionOverride=${STRATOS_VERSION}} \
      ${STRATOS_COMMIT:+-p:SourceRevisionId=${STRATOS_COMMIT}}

# ---- Final image ----------------------------------------------------------------------------------------------------
FROM mcr.microsoft.com/dotnet/aspnet:10.0 AS final
ARG TARGETARCH
ARG JELLYFIN_FFMPEG_VERSION=8.1.3-1

# jellyfin-ffmpeg: pinned portable build (GPL-3.0-or-later), verified by SHA-256 and run as a subprocess (REL-07).
# libchromaprint-tools: fpcalc, for intro detection. curl: the healthcheck and asset download.
# xz-utils & ca-certificates: unpack and fetch jellyfin-ffmpeg.
# libicu comes with the base image; the check below fails the build if it ever does not (text sorting needs it).
RUN apt-get update \
 && apt-get install -y --no-install-recommends libchromaprint-tools curl ca-certificates xz-utils \
 && rm -rf /var/lib/apt/lists/* \
 && ldconfig -p | grep -q 'libicuuc' \
 && case "${TARGETARCH:-amd64}" in \
      amd64) \
        FFMPEG_ARCH="linux64"; \
        FFMPEG_SHA256="b86dc023c64a5a9a410e6e3a938a970460214fae78f31c1553c9f88f1c289b6a";; \
      arm64) \
        FFMPEG_ARCH="linuxarm64"; \
        FFMPEG_SHA256="7bc8e8d0986f7f4693f63e9728570f671f07b6e21c05d5465dd7ce461d1631dc";; \
      *) \
        echo "Unsupported architecture for jellyfin-ffmpeg: ${TARGETARCH}" >&2; exit 1;; \
    esac \
 && mkdir -p /usr/lib/jellyfin-ffmpeg \
 && curl -fsSL -o /tmp/jellyfin-ffmpeg.tar.xz \
      "https://github.com/jellyfin/jellyfin-ffmpeg/releases/download/v${JELLYFIN_FFMPEG_VERSION}/jellyfin-ffmpeg_${JELLYFIN_FFMPEG_VERSION}_portable_${FFMPEG_ARCH}-gpl.tar.xz" \
 && echo "${FFMPEG_SHA256}  /tmp/jellyfin-ffmpeg.tar.xz" | sha256sum -c - \
 && tar -xf /tmp/jellyfin-ffmpeg.tar.xz -C /usr/lib/jellyfin-ffmpeg \
 && rm /tmp/jellyfin-ffmpeg.tar.xz \
 && chmod 755 /usr/lib/jellyfin-ffmpeg/ffmpeg /usr/lib/jellyfin-ffmpeg/ffprobe \
 && ln -s /usr/lib/jellyfin-ffmpeg/ffmpeg /usr/local/bin/ffmpeg \
 && ln -s /usr/lib/jellyfin-ffmpeg/ffprobe /usr/local/bin/ffprobe \
 && ffmpeg -version | head -1 && fpcalc -version

# The base image's non-root user `app` (UID 1654, $APP_UID); bind-mounted folders must be writable by 1654:1654
# (or run the container with `user:`).
RUN mkdir -p /config /cache /app \
 && chown app:app /config /cache

WORKDIR /app
COPY --from=build /out/app/ ./
COPY --from=admin /out/admin/ ./admin/
COPY --from=web /out/web/ ./web/
# The licence texts and the notices for the programs in this image (AGPL-3.0 section 4 and 5, LGPL, GPL).
COPY LICENSE.md THIRD-PARTY-NOTICES.md /usr/share/doc/stratos/
COPY LICENSES/ /usr/share/doc/stratos/LICENSES/

ENV DOTNET_SYSTEM_GLOBALIZATION_INVARIANT=false \
    STRATOS_DATA_DIR=/config \
    Stratos__CacheDir=/cache \
    Stratos__HttpPort=8790 \
    STRATOS_FFMPEG_PATH=/usr/lib/jellyfin-ffmpeg \
    HOME=/config

USER app
VOLUME ["/config", "/cache"]
# 8790: Stratos API and /admin. 8096: the Jellyfin-compatible API. UDP 7359: Jellyfin client discovery (needs host networking).
EXPOSE 8790 8096
HEALTHCHECK --interval=30s --timeout=5s --start-period=40s --retries=3 \
  CMD curl -fsS http://127.0.0.1:8790/health/ready >/dev/null || exit 1
ENTRYPOINT ["dotnet", "Stratos.MediaServer.dll"]
