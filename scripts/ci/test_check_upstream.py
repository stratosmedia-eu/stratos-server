#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""Tests for check-upstream.py (G48). Run: python3 -I scripts/ci/test_check_upstream.py"""
import importlib.util
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location("check_upstream", Path(__file__).with_name("check-upstream.py"))
cu = importlib.util.module_from_spec(spec)
spec.loader.exec_module(cu)

DERIVED = ("// SPDX-License-Identifier: GPL-3.0-only\n"
           "// Copyright (c) Stratos Contributors. Modified: test.\n"
           "// Derived from: jellyfin/Emby.Naming/TV/X.cs @ ca0f16e\n"
           "class A {}\n")
README = "| Folder | Source | Commit | License | Use |\n|---|---|---|---|---|\n| `jellyfin` | github.com/jellyfin/jellyfin | `ca0f16e` | GPL | x |\n"
ROW = "| `src/sms/A.cs` | jellyfin/jellyfin | `Emby.Naming/TV/X.cs` | `ca0f16e` | GPL-3.0-only |\n"
UPSTREAM = "| Our path | Source repo | Source path | Commit | License |\n|---|---|---|---|---|\n"


class CheckUpstreamTests(unittest.TestCase):
    def run_repo(self, files: dict[str, str], rows: str = "") -> list[str]:
        with tempfile.TemporaryDirectory() as tmp:
            root = Path(tmp)
            files = {"upstream/README.md": README, "UPSTREAM.md": UPSTREAM + rows, **files}
            for rel, text in files.items():
                p = root / rel
                p.parent.mkdir(parents=True, exist_ok=True)
                p.write_text(text, encoding="utf-8")
            subprocess.run(["git", "init", "-q"], cwd=root, check=True)
            subprocess.run(["git", "add", "-A"], cwd=root, check=True)
            return cu.check(root)

    def test_clean_repo_passes(self):
        errs = self.run_repo({"src/sms/A.cs": DERIVED}, ROW)
        self.assertEqual(errs, [])

    def test_derived_without_upstream_row_fails(self):
        errs = self.run_repo({"src/sms/A.cs": DERIVED}, "")
        self.assertTrue(any("has 'Derived from:' header but no row in UPSTREAM.md" in e for e in errs), errs)

    def test_upstream_row_missing_file_fails(self):
        errs = self.run_repo({}, ROW)
        self.assertTrue(any("file does not exist" in e for e in errs), errs)

    def test_upstream_row_file_without_derived_header_fails(self):
        errs = self.run_repo({"src/sms/A.cs": "class A {}\n"}, ROW)
        self.assertTrue(any("tracked file has no 'Derived from:' header" in e for e in errs), errs)

    def test_duplicate_row_fails(self):
        errs = self.run_repo({"src/sms/A.cs": DERIVED}, ROW + ROW)
        self.assertTrue(any("lists 'src/sms/A.cs' more than once" in e for e in errs), errs)

    def test_commit_mismatch_fails(self):
        diff_row = "| `src/sms/A.cs` | jellyfin/jellyfin | `Emby.Naming/TV/X.cs` | `1111111` | GPL-3.0-only |\n"
        errs = self.run_repo({"src/sms/A.cs": DERIVED}, diff_row)
        self.assertTrue(any("commit in header differs from UPSTREAM.md" in e for e in errs), errs)


if __name__ == "__main__":
    unittest.main()
