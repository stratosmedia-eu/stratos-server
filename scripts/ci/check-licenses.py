#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""Licence gate (FND-04.4, DECISIONS.md D-01 / D-12).

Checks the licence of every NuGet package (direct and transitive) of every project under src/, against the
policy of the product folder the project lives in:

  permissive : src/shared, src/smrs      -> MIT, Apache-2.0, BSD, ISC (no copyleft at all)
  gpl-compat : src/sms, src/client-libs, src/ssm, src/node
                                         -> anything GPL-3.0-compatible (adds MPL-2.0, LGPL, GPL-3.0)

Needs a prior `dotnet restore` (it reads obj/project.assets.json via `dotnet list package`) and the NuGet
global-packages folder (it reads each package's .nuspec). Packages whose licence cannot be determined, or
that are not allowed, fail the gate unless scripts/ci/license-overrides.json lists them ("packages": verified
licence with evidence; "unreviewed": passes with a warning until the owner decides).

Usage: check-licenses.py [repo-root]
"""
import json
import os
import re
import subprocess
import sys
import xml.etree.ElementTree as ET
from pathlib import Path

PERMISSIVE = {"MIT", "Apache-2.0", "BSD-2-Clause", "BSD-3-Clause", "ISC", "0BSD"}
GPL_COMPAT = PERMISSIVE | {
    "MPL-2.0", "LGPL-2.1-only", "LGPL-2.1-or-later", "LGPL-3.0-only", "LGPL-3.0-or-later",
    "GPL-3.0-only", "GPL-3.0-or-later", "Zlib", "Unlicense", "CC0-1.0", "BSL-1.0",
    # Npgsql (DB-01). Permissive, MIT-style, OSI-approved; kept out of PERMISSIVE until the owner wants it there.
    "PostgreSQL",
}

# product folder under src/ -> (policy name, allowed set)
POLICY = {
    "shared": ("permissive", PERMISSIVE),
    "smrs": ("permissive", PERMISSIVE),
    "sms": ("gpl-compat", GPL_COMPAT),
    "client-libs": ("gpl-compat", GPL_COMPAT),
    "ssm": ("gpl-compat", GPL_COMPAT),
    "node": ("gpl-compat", GPL_COMPAT),
}

# Old-style <licenseUrl> values that map to an SPDX id (lower-cased, scheme and trailing slash stripped).
URL_MAP = {
    "licenses.nuget.org/mit": "MIT",
    "opensource.org/licenses/mit": "MIT",
    "opensource.org/licenses/mit-license.php": "MIT",
    "licenses.nuget.org/apache-2.0": "Apache-2.0",
    "www.apache.org/licenses/license-2.0": "Apache-2.0",
    "www.apache.org/licenses/license-2.0.html": "Apache-2.0",
    "www.apache.org/licenses/license-2.0.txt": "Apache-2.0",
    "opensource.org/licenses/apache-2.0": "Apache-2.0",
    "opensource.org/licenses/bsd-3-clause": "BSD-3-Clause",
    "licenses.nuget.org/bsd-3-clause": "BSD-3-Clause",
    "opensource.org/licenses/bsd-2-clause": "BSD-2-Clause",
}


def nuget_root() -> Path:
    out = subprocess.run(["dotnet", "nuget", "locals", "global-packages", "-l"],
                         capture_output=True, text=True, check=True).stdout
    return Path(out.split("global-packages:", 1)[1].strip())


def read_license(nuspec: Path) -> str | None:
    """Returns an SPDX expression, or None when it cannot be determined."""
    root = ET.parse(nuspec).getroot()
    meta = next(e for e in root if e.tag.endswith("metadata"))
    for el in meta:
        tag = el.tag.split("}")[-1]
        if tag == "license" and el.get("type") == "expression" and el.text:
            return el.text.strip()
    for el in meta:
        if el.tag.split("}")[-1] == "licenseUrl" and el.text:
            url = re.sub(r"^https?://", "", el.text.strip().lower()).rstrip("/")
            if url in URL_MAP:
                return URL_MAP[url]
    return None


def expression_ok(expr: str, allowed: set[str]) -> bool:
    """Evaluates an SPDX expression: OR = any branch allowed, AND = all, WITH exceptions are not accepted."""
    tokens = re.findall(r"\(|\)|[^\s()]+", expr)
    pos = 0

    def parse_or() -> bool:
        nonlocal pos
        result = parse_and()
        while pos < len(tokens) and tokens[pos].upper() == "OR":
            pos += 1
            result = parse_and() or result
        return result

    def parse_and() -> bool:
        nonlocal pos
        result = parse_atom()
        while pos < len(tokens) and tokens[pos].upper() == "AND":
            pos += 1
            result = parse_atom() and result
        return result

    def parse_atom() -> bool:
        nonlocal pos
        tok = tokens[pos]
        pos += 1
        if tok == "(":
            result = parse_or()
            pos += 1  # ')'
            return result
        if pos < len(tokens) and tokens[pos].upper() == "WITH":
            pos += 2
            return False
        return tok.rstrip("+") in allowed or (tok.endswith("+") and tok.rstrip("+") in allowed)

    try:
        return parse_or()
    except IndexError:
        return False


def packages_of(project: Path) -> set[tuple[str, str]]:
    out = subprocess.run(
        ["dotnet", "list", str(project), "package", "--include-transitive", "--format", "json"],
        capture_output=True, text=True)
    if out.returncode != 0:
        sys.exit(f"dotnet list package failed for {project}:\n{out.stdout}\n{out.stderr}")
    found: set[tuple[str, str]] = set()
    for proj in json.loads(out.stdout).get("projects", []):
        for fw in proj.get("frameworks", []):
            for key in ("topLevelPackages", "transitivePackages"):
                for pkg in fw.get(key, []):
                    found.add((pkg["id"], pkg["resolvedVersion"]))
    return found


def main() -> int:
    repo = Path(sys.argv[1] if len(sys.argv) > 1 else ".").resolve()
    overrides_file = repo / "scripts" / "ci" / "license-overrides.json"
    config = json.loads(overrides_file.read_text()) if overrides_file.exists() else {}
    overrides = config.get("packages", {})
    unreviewed = config.get("unreviewed", {})
    warnings: set[str] = set()
    cache = nuget_root()
    failures: list[str] = []
    checked = 0

    for product, (policy, allowed) in POLICY.items():
        for project in sorted((repo / "src" / product).rglob("*.csproj")):
            rel = project.relative_to(repo).as_posix()
            for pkg_id, version in sorted(packages_of(project)):
                checked += 1
                nuspec = cache / pkg_id.lower() / version.lower() / f"{pkg_id.lower()}.nuspec"
                if pkg_id in overrides:
                    expr = overrides[pkg_id]["license"]
                elif nuspec.exists():
                    expr = read_license(nuspec)
                else:
                    failures.append(f"{rel}: {pkg_id} {version}: not in the NuGet cache (restore first)")
                    continue
                if expr is None and pkg_id in unreviewed:
                    warnings.add(f"{rel}: {pkg_id} {version}: unreviewed licence: {unreviewed[pkg_id]}")
                elif expr is None:
                    failures.append(f"{rel}: {pkg_id} {version}: licence unknown "
                                    f"(add it to scripts/ci/license-overrides.json with a reason)")
                elif not expression_ok(expr, allowed):
                    failures.append(f"{rel}: {pkg_id} {version}: '{expr}' is not allowed for {policy} projects")

    print(f"Checked {checked} package references across src/.")
    for line in sorted(warnings):
        print(f"::warning::{line}" if os.environ.get("GITHUB_ACTIONS") else f"WARN {line}")
    for line in sorted(set(failures)):
        print(f"::error::{line}" if os.environ.get("GITHUB_ACTIONS") else f"FAIL {line}")
    return 1 if failures else 0


if __name__ == "__main__":
    sys.exit(main())
