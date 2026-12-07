#!/usr/bin/env bash
# SPDX-License-Identifier: AGPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
# Builds the official server image (REL-01) from the current checkout, with the version and the commit the AGPL source
# link (HOST-08, sourceUrl) is made from: a build on tag vX.Y.Z reports X.Y.Z and links to that tag; any other commit
# reports X.Y.Z-alpha.0.N and links to the commit. A working tree with changes is refused unless STRATOS_ALLOW_DIRTY=1
# (the image then says it is a modified build).
# Usage: bash scripts/docker-build.sh [image-name]        (default image name: stratos-sms:<version>, also tagged :local)
set -euo pipefail
cd "$(dirname "$0")/.."

commit="$(git rev-parse HEAD)"
dirty=false
if [ -n "$(git status --porcelain)" ]; then
  [ "${STRATOS_ALLOW_DIRTY:-}" = 1 ] || { echo "the working tree has changes; commit them, or set STRATOS_ALLOW_DIRTY=1" >&2; exit 2; }
  dirty=true
fi

# git describe: vX.Y.Z on a tag, vX.Y.Z-N-gHASH after it; without any tag, a placeholder below the first release.
if described="$(git describe --tags --match 'v[0-9]*' --long 2>/dev/null)"; then
  tag="${described%-*-g*}"
  count="${described#"$tag"-}"; count="${count%%-g*}"
  version="${tag#v}"
  [ "$count" = 0 ] || version="$version-alpha.0.$count"
else
  version="0.1.0-alpha.0.$(git rev-list --count HEAD)"
fi

image="${1:-stratos-sms:${version//+/-}}"
docker build \
  --build-arg "STRATOS_VERSION=$version" \
  --build-arg "STRATOS_COMMIT=$commit" \
  --build-arg "STRATOS_SOURCE_DIRTY=$dirty" \
  -t "$image" -t stratos-sms:local .
echo "built $image (version $version, commit ${commit:0:12}, modified: $dirty)"
