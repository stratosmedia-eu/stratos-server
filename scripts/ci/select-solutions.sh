#!/usr/bin/env bash
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
# Chooses which solutions CI builds and tests (FND-04.1, D-12) and writes a GitHub matrix to $GITHUB_OUTPUT.
#   manual run / contract change      -> Stratos.slnx only (full CI)
#   pull request and push to main     -> only the product solutions whose folders changed
#   (the main agent pushes main after every commit, so a full build per push would burn the private-repo minutes)
# Also writes deps=true when package or CI inputs changed, so the vulnerability and licence gates only run then.
# Usage: select-solutions.sh <event-name> [base-sha]   (base: PR base sha, or the previous head for a push)
set -euo pipefail
event="$1"
base="${2:-}"

# Contract changes: shared MIT libs, build props, SDK pin, CI itself. They can break any product.
full_re='^(src/shared/|tests/shared/|Directory\.|global\.json|\.editorconfig|\.github/|scripts/ci/|Stratos\.slnx$)'

entries=()
add() { entries+=("{\"name\":\"$1\",\"solution\":\"$2\",\"android\":$3}"); }

deps=false
zero='0000000000000000000000000000000000000000'
if [[ "$event" == "workflow_dispatch" || ( -z "${CHANGED_FILES:-}" && ( -z "$base" || "$base" == "$zero" ) ) ]] \
   || { [[ -z "${CHANGED_FILES:-}" ]] && ! git cat-file -e "$base^{commit}" 2>/dev/null; }; then
  # Manual run, first push of a branch, or a base we can't see: build everything.
  add Full Stratos.slnx true
  deps=true
else
  # CHANGED_FILES overrides the git diff (for testing this script by hand).
  if [[ "$event" == "pull_request" ]]; then from="$(git merge-base "$base" HEAD 2>/dev/null || echo "$base")"; else from="$base"; fi
  changed="${CHANGED_FILES:-$(git diff --name-only "$from" HEAD)}"
  if grep -Eq '(\.csproj$|^Directory\.Packages\.props$|^global\.json$|^scripts/ci/|^src/smp-tv-web/(package\.json|package-lock\.json)|^\.github/)' <<<"$changed"; then deps=true; fi
  echo "Changed files:"; echo "$changed" | sed 's/^/  /'
  if grep -Eq "$full_re" <<<"$changed"; then
    add Full Stratos.slnx true
  else
    has() { grep -Eq "$1" <<<"$changed"; }
    if has '^(src|tests)/sms/|^Stratos\.Sms\.slnx$'; then add SMS Stratos.Sms.slnx false; fi
    if has '^(src|tests)/(client-libs|ssm)/|^Stratos\.Ssm\.slnx$'; then add SSM Stratos.Ssm.slnx true; fi
    if has '^(src|tests)/smrs/|^Stratos\.Smrs\.slnx$'; then add SMRS Stratos.Smrs.slnx false; fi
  fi
fi

if ((${#entries[@]})); then
  matrix="{\"include\":[$(IFS=,; echo "${entries[*]}")]}"
else
  matrix='{"include":[]}'
fi
echo "Matrix: $matrix"
echo "matrix=$matrix" >> "${GITHUB_OUTPUT:-/dev/null}"
echo "any=$([[ ${#entries[@]} -gt 0 ]] && echo true || echo false)" >> "${GITHUB_OUTPUT:-/dev/null}"
echo "Gates: $deps"
echo "deps=$deps" >> "${GITHUB_OUTPUT:-/dev/null}"
