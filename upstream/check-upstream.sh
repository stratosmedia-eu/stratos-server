#!/usr/bin/env bash
# Reports which upstream sources moved past the commits pinned in fetch-upstream.sh, and which files
# listed in UPSTREAM.md (code we adapted) changed upstream since their recorded commit.
# jellyfin is compared with its latest release (we pin stable releases); everything else with HEAD.
# Needs git and an authenticated gh. Changes nothing.
# Usage (from anywhere): bash upstream/check-upstream.sh
set -euo pipefail
cd "$(dirname "$0")"

slug() { local s=${1#https://github.com/}; echo "${s%.git}"; }

echo "## Pins"
grep -E '^fetch ' fetch-upstream.sh | while read -r _ name url commit; do
  head=$(timeout 30 git ls-remote "$url" HEAD | cut -f1)
  if [ "$head" = "$commit" ]; then
    printf '%-28s %s  same\n' "$name" "${commit:0:9}"
  else
    printf '%-28s %s  NEW %s\n' "$name" "${commit:0:9}" "${head:0:9}"
  fi
done
jf_release=$(gh release view -R jellyfin/jellyfin --json tagName --jq .tagName)
echo "jellyfin latest release: $jf_release"

echo
echo "## Adapted files changed upstream"
# Rows of UPSTREAM.md: | our path | repo | `source path`, … | `commit` | license |
python3 -I - ../UPSTREAM.md <<'EOF' | sort -u | while IFS=$'\t' read -r repo commit path; do
import re, sys
for line in open(sys.argv[1], encoding="utf-8"):
    c = [x.strip() for x in line.split("|")]
    if len(c) < 6 or not re.match(r"`(src|tests)/", c[1]):
        continue
    for p in re.findall(r"`([^`]+)`", c[3]):
        print(f"{c[2]}\t{c[4].strip('`')}\t{p}")
EOF
  target=HEAD
  [ "$repo" = "jellyfin/jellyfin" ] && target=$jf_release
  key="$repo $commit $target"
  if [ "$key" != "${last_key:-}" ]; then
    changed=$(gh api "repos/$repo/compare/$commit...$target" --jq '.files[].filename')
    last_key=$key
  fi
  if grep -qxF "$path" <<<"$changed"; then
    echo "CHANGED  $repo  $path  ($commit...$target)"
  fi
done
echo "(end)"
