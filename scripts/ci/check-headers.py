#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""Header and provenance gate (FND-06, "License Headers" and "Upstream code" rules).

Checks, for every .cs / .ts / .js / .sql / .py file under src/, tests/, and the mirrored plugin template (git-tracked files only):

  1. Line 1 is an SPDX line (`//` or `--` comment) whose id matches the product folder (a derived file in the server
     may keep GPL-3.0-only), and a
     `Copyright (c)` line follows within the first few lines.
  2. Every `Derived from: <upstream folder>/<path> @ <commit>` line has a row in UPSTREAM.md for that file
     naming the same source paths and commit, and the commit matches the pin in upstream/README.md.
  3. Every UPSTREAM.md row points at an existing file that carries a matching `Derived from:` header.
  4. No `Derived from:` line in src/shared (copying is forbidden there; tests/shared too).

Needs nothing but git and Python 3; no restore, no build.

Usage: check-headers.py [repo-root]
"""
import re
import subprocess
import sys
from pathlib import Path

EXTENSIONS = {".cs", ".ts", ".js", ".sql", ".py"}

# product folder (second path segment of src/<product>, tests/<product>) -> SPDX id (code-style.md)
SPDX_BY_PRODUCT = {
    "shared": "MIT",
    "smrs": "AGPL-3.0-only",
    "sms": "AGPL-3.0-only",
    "client-libs": "GPL-3.0-only",
    "ssm": "GPL-3.0-only",
    "smp-tv-web": "GPL-3.0-only",
    "node": "GPL-3.0-only",
    "cross": "AGPL-3.0-only",
}
NO_COPY_PRODUCTS = {"shared"}
# A file adapted from upstream keeps the upstream licence (D-01, 2026-10-18): in the AGPL server, a file derived from
# GPL-3.0-only code stays GPL-3.0-only, which the AGPL allows to be combined with (GPLv3/AGPLv3 section 13).
DERIVED_ALSO_ALLOWED = {"sms": {"GPL-3.0-only"}, "smrs": {"GPL-3.0-only"}}

# Generated or template-owned output, skipped by an explicit list.
SKIP_DIRS = {"bin", "obj", "node_modules", ".vs"}
# Uno template stubs (Platforms/*) in the Uno app (SSM; SMP is gone, FORK-02): path prefix and the directory name that marks them.
SKIP_UNO_STUBS = (("src/ssm/", "Platforms"),)
# Fork apps (FORK-01, D-59): whole Moonfin forks keep the headers they came with (MPL-2.0, GPL-3.0, or none); see src/apps/README.md.
SKIP_PREFIXES = ("src/apps/",)

COMMENT = r"(?://|--|#)"
SPDX_RE = re.compile(rf"^(?://|--|#)\s*SPDX-License-Identifier:\s*(\S+)\s*$")
COPYRIGHT_RE = re.compile(rf"^(?://|--|#)\s*Copyright \(c\)\s+\S")
DERIVED_RE = re.compile(rf"^{COMMENT}\s*Derived from:\s*(\S+?)/(\S+)\s+@\s+([0-9a-f]{{7,40}})\s*$")
HEADER_LINES = 12  # lines scanned for copyright / Derived from


def tracked_files(root: Path) -> list[str]:
    out = subprocess.run(["git", "ls-files", "-z", "--", "src", "tests", "templates/stratos-plugin-template"], cwd=root,
                         capture_output=True, text=True, check=True).stdout
    return [p for p in out.split("\0") if p]


def is_skipped(rel: str) -> bool:
    if rel.startswith(SKIP_PREFIXES):
        return True
    parts = rel.split("/")
    if SKIP_DIRS & set(parts[:-1]):
        return True
    return any(rel.startswith(prefix) and marker in parts for prefix, marker in SKIP_UNO_STUBS)


def expand_braces(text: str) -> list[str]:
    """`a/{B,C}.cs` -> ['a/B.cs', 'a/C.cs'] (one level, which is all UPSTREAM.md uses)."""
    m = re.search(r"\{([^{}]*)\}", text)
    if not m:
        return [text]
    return [r for alt in m.group(1).split(",") for r in expand_braces(text[:m.start()] + alt.strip() + text[m.end():])]


def parse_pins(readme: Path) -> dict[str, str]:
    """upstream/README.md table: folder -> pinned commit."""
    pins = {}
    for line in readme.read_text(encoding="utf-8").splitlines():
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if len(cells) >= 3 and re.fullmatch(r"`[^`]+`", cells[0]) and re.fullmatch(r"`[0-9a-f]{7,40}`", cells[2]):
            pins[cells[0].strip("`")] = cells[2].strip("`")
    return pins


def parse_upstream_md(path: Path) -> tuple[dict[str, dict], list[str]]:
    """UPSTREAM.md rows: our path -> {folder, paths, commit}. Second value: malformed rows."""
    rows, problems = {}, []
    for line in path.read_text(encoding="utf-8").splitlines():
        cells = [c.strip() for c in line.strip().strip("|").split("|")]
        if not line.startswith("|") or len(cells) < 4 or not cells[0].startswith("`"):
            continue
        ours = cells[0].strip("`")
        commit = re.fullmatch(r"`([0-9a-f]{7,40})`", cells[3])
        if not commit:
            problems.append(f"UPSTREAM.md row for {ours}: commit column is not a `hash`")
            continue
        sources = [t for t in re.findall(r"`([^`]+)`", cells[2]) if "/" in t]
        paths = {p for t in sources for p in expand_braces(t)}
        if ours in rows:
            problems.append(f"UPSTREAM.md lists {ours} twice")
        rows[ours] = {"folder": cells[1].split("/")[-1], "paths": paths, "commit": commit.group(1)}
    return rows, problems


def commits_match(a: str, b: str) -> bool:
    return a.startswith(b) or b.startswith(a)


def check(root: Path) -> list[str]:
    errors: list[str] = []
    pins = parse_pins(root / "upstream" / "README.md")
    rows, problems = parse_upstream_md(root / "UPSTREAM.md")
    errors += problems
    derived_files: dict[str, dict] = {}

    for rel in tracked_files(root):
        if Path(rel).suffix not in EXTENSIONS or is_skipped(rel):
            continue
        path = root / rel
        if not path.is_file():
            continue
        lines = path.read_text(encoding="utf-8-sig", errors="replace").splitlines()[:HEADER_LINES]
        product = "shared" if rel.startswith("templates/stratos-plugin-template/") else rel.split("/")[1] if rel.count("/") >= 2 else ""
        expected = SPDX_BY_PRODUCT.get(product)
        if expected is None:
            errors.append(f"{rel}: unknown product folder '{product}' (add it to SPDX_BY_PRODUCT)")
            continue

        derived = [m.groups() for m in map(DERIVED_RE.match, lines) if m]
        for line in lines:
            if "Derived from:" in line and not DERIVED_RE.match(line):
                errors.append(f"{rel}: malformed 'Derived from:' line (one source per line: 'Derived from: <folder>/<path> @ <commit>'; names of functions go in the Modified line)")
        spdx_index = 1 if path.suffix == ".py" and lines and lines[0].startswith("#!") else 0
        spdx = SPDX_RE.match(lines[spdx_index]) if len(lines) > spdx_index else None
        if not spdx:
            errors.append(f"{rel}: line 1 is not an SPDX-License-Identifier comment")
        elif spdx.group(1) != expected and not (derived and spdx.group(1) in DERIVED_ALSO_ALLOWED.get(product, set())):
            errors.append(f"{rel}: SPDX id '{spdx.group(1)}' but {product} requires '{expected}'")
        if not any(COPYRIGHT_RE.match(l) for l in lines[spdx_index + 1:]):
            errors.append(f"{rel}: no 'Copyright (c)' line after the SPDX line")

        if derived:
            if product in NO_COPY_PRODUCTS:
                errors.append(f"{rel}: 'Derived from:' in {product}, where copying upstream code is forbidden")
            derived_files[rel] = {"sources": {(f, p) for f, p, _ in derived}, "commits": {c for _, _, c in derived}}
            for folder, _, commit in derived:
                pin = pins.get(folder)
                if pin is None:
                    errors.append(f"{rel}: 'Derived from: {folder}/...' names a folder not in upstream/README.md")
                elif not commits_match(pin, commit):
                    errors.append(f"{rel}: derived commit {commit} differs from the pin {pin} for {folder}")

    for rel, info in derived_files.items():
        row = rows.get(rel)
        if row is None:
            errors.append(f"{rel}: has 'Derived from:' but no row in UPSTREAM.md")
            continue
        header_paths = {p for _, p in info["sources"]}
        if {f for f, _ in info["sources"]} != {row["folder"]}:
            errors.append(f"{rel}: header names a different upstream repo than UPSTREAM.md ({row['folder']})")
        if header_paths != row["paths"]:
            diff = sorted(header_paths ^ row["paths"])
            errors.append(f"{rel}: source paths differ between header and UPSTREAM.md: {', '.join(diff)}")
        if not all(commits_match(row["commit"], c) for c in info["commits"]):
            errors.append(f"{rel}: commit in header differs from UPSTREAM.md ({row['commit']})")

    for ours in rows:
        if ours not in derived_files:
            exists = (root / ours).is_file()
            errors.append(f"UPSTREAM.md row {ours}: " + ("file has no 'Derived from:' header" if exists else "file does not exist"))
    return errors


def main() -> int:
    root = Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()
    errors = check(root)
    for e in errors:
        print(f"ERROR: {e}")
    print(f"check-headers: {'FAILED, ' + str(len(errors)) + ' problem(s)' if errors else 'OK'}")
    return 1 if errors else 0


if __name__ == "__main__":
    sys.exit(main())
