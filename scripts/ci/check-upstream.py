#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""Upstream provenance check (G48, "Upstream code" reuse rules, UPSTREAM-R1).

Checks that UPSTREAM.md and file headers stay strictly in sync:
  1. Every tracked file in the repository with a 'Derived from:' header must have a row in UPSTREAM.md.
  2. Every row in UPSTREAM.md must point to an existing file that carries a 'Derived from:' header.
  3. No duplicate rows in UPSTREAM.md.
  4. Commits and source paths match between file headers and UPSTREAM.md rows.
  5. Commits match the pins in upstream/README.md when present.

Usage: check-upstream.py [repo-root]
"""
import re
import subprocess
import sys
from pathlib import Path

COMMENT = r"(?://|--|#|<!--|/\*)"
DERIVED_RE = re.compile(rf"^{COMMENT}\s*Derived from:\s*(\S+?)/(\S+)\s+@\s+([0-9a-f]{{7,40}})")
HEADER_LINES = 15


def tracked_files(root: Path) -> list[str]:
    """All git-tracked files in the repository."""
    out = subprocess.run(
        ["git", "ls-files", "-z"],
        cwd=root,
        capture_output=True,
        text=True,
        check=True,
    ).stdout
    return [p for p in out.split("\0") if p]


def expand_braces(text: str) -> list[str]:
    """Expand simple brace notation: `a/{B,C}.cs` -> ['a/B.cs', 'a/C.cs']."""
    m = re.search(r"\{([^{}]*)\}", text)
    if not m:
        return [text]
    return [
        r
        for alt in m.group(1).split(",")
        for r in expand_braces(text[:m.start()] + alt.strip() + text[m.end():])
    ]


def parse_pins(readme: Path) -> dict[str, str]:
    """Parse upstream/README.md table for pinned commits: folder -> commit."""
    if not readme.is_file():
        return {}
    pins = {}
    for line in readme.read_text(encoding="utf-8").splitlines():
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if len(cells) >= 3 and re.fullmatch(r"`[^`]+`", cells[0]) and re.fullmatch(r"`[0-9a-f]{7,40}`", cells[2]):
            pins[cells[0].strip("`")] = cells[2].strip("`")
    return pins


def parse_upstream_md(path: Path) -> tuple[dict[str, dict], list[str]]:
    """Parse UPSTREAM.md table: our path -> {folder, paths, commit, license, line}.

    Returns (rows, problems).
    """
    if not path.is_file():
        return {}, [f"Missing {path.name}"]
    rows: dict[str, dict] = {}
    problems: list[str] = []
    for line_num, line in enumerate(path.read_text(encoding="utf-8").splitlines(), start=1):
        if not line.startswith("|"):
            continue
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if len(cells) < 4 or not cells[0].startswith("`"):
            continue
        ours = cells[0].strip("`")
        commit_match = re.fullmatch(r"`([0-9a-f]{7,40})`", cells[3])
        if not commit_match:
            problems.append(f"UPSTREAM.md line {line_num}: commit column for '{ours}' is not a valid commit hash in backticks")
            continue
        sources = [t for t in re.findall(r"`([^`]+)`", cells[2]) if "/" in t]
        paths = {p for t in sources for p in expand_braces(t)}
        license_str = cells[4] if len(cells) > 4 else ""
        if ours in rows:
            problems.append(f"UPSTREAM.md lists '{ours}' more than once (duplicate row at line {line_num})")
        rows[ours] = {
            "folder": cells[1].split("/")[-1],
            "paths": paths,
            "commit": commit_match.group(1),
            "license": license_str,
            "line": line_num,
        }
    return rows, problems


def commits_match(a: str, b: str) -> bool:
    return a.startswith(b) or b.startswith(a)


def find_derived_in_file(path: Path) -> list[tuple[str, str, str]]:
    """Return list of (folder, path, commit) from 'Derived from:' header lines."""
    try:
        lines = path.read_text(encoding="utf-8-sig", errors="replace").splitlines()[:HEADER_LINES]
    except Exception:
        return []
    results = []
    for line in lines:
        m = DERIVED_RE.match(line)
        if m:
            results.append((m.group(1), m.group(2), m.group(3)))
    return results


def check(root: Path) -> list[str]:
    errors: list[str] = []
    upstream_md = root / "UPSTREAM.md"
    pins = parse_pins(root / "upstream" / "README.md")
    rows, problems = parse_upstream_md(upstream_md)
    errors.extend(problems)

    all_tracked = tracked_files(root)
    tracked_set = set(all_tracked)

    derived_files: dict[str, dict] = {}

    for rel in all_tracked:
        p = root / rel
        if not p.is_file():
            continue
        derived = find_derived_in_file(p)
        if derived:
            derived_files[rel] = {
                "sources": {(f, path) for f, path, _ in derived},
                "commits": {c for _, _, c in derived},
            }
            for folder, _, commit in derived:
                if folder in pins and not commits_match(pins[folder], commit):
                    errors.append(f"{rel}: derived commit {commit} differs from pin {pins[folder]} for {folder}")

    # Check that every tracked file with 'Derived from:' has a row in UPSTREAM.md
    for rel, info in derived_files.items():
        row = rows.get(rel)
        if row is None:
            errors.append(f"{rel}: has 'Derived from:' header but no row in UPSTREAM.md")
            continue
        header_paths = {p for _, p in info["sources"]}
        if {f for f, _ in info["sources"]} != {row["folder"]}:
            errors.append(f"{rel}: header names upstream repo '{','.join(f for f,_ in info['sources'])}' but UPSTREAM.md specifies '{row['folder']}'")
        if header_paths and row["paths"] and header_paths != row["paths"]:
            diff = sorted(header_paths ^ row["paths"])
            errors.append(f"{rel}: source paths differ between header and UPSTREAM.md: {', '.join(diff)}")
        if not all(commits_match(row["commit"], c) for c in info["commits"]):
            errors.append(f"{rel}: commit in header differs from UPSTREAM.md ({row['commit']})")

    # Check that every row in UPSTREAM.md points to an existing file that carries 'Derived from:'
    for ours, row in rows.items():
        if ours not in tracked_set:
            exists = (root / ours).is_file()
            if not exists:
                errors.append(f"UPSTREAM.md row '{ours}' (line {row['line']}): file does not exist")
            else:
                errors.append(f"UPSTREAM.md row '{ours}' (line {row['line']}): file exists on disk but is not tracked by git")
        elif ours not in derived_files:
            errors.append(f"UPSTREAM.md row '{ours}' (line {row['line']}): tracked file has no 'Derived from:' header")

    return errors


def main() -> int:
    root = Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()
    errors = check(root)
    for e in errors:
        print(f"ERROR: {e}")
    if errors:
        print(f"check-upstream: FAILED, {len(errors)} problem(s)")
        return 1
    print("check-upstream: OK")
    return 0


if __name__ == "__main__":
    sys.exit(main())
