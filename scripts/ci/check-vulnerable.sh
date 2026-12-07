#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
# Fails when any project of the given solution references a package with a known vulnerability, direct or
# transitive (FND-04.3). `dotnet list package --vulnerable` always exits 0, so the output is checked.
# Usage: check-vulnerable.sh <solution>
set -uo pipefail
out="$(dotnet list "$1" package --vulnerable --include-transitive 2>&1)"
status=$?
echo "$out" | grep -v "has no vulnerable packages" || true
if ((status != 0)) || grep -q "has the following vulnerable packages" <<<"$out"; then
  echo "::error::Vulnerable packages found (or the audit could not run)."
  exit 1
fi
echo "No vulnerable packages."
