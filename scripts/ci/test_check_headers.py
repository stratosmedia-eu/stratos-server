#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""Tests for check-headers.py (FND-06.4). Run: python3 -I scripts/ci/test_check_headers.py"""
import importlib.util
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location("check_headers", Path(__file__).with_name("check-headers.py"))
ch = importlib.util.module_from_spec(spec)
spec.loader.exec_module(ch)

GOOD = "// SPDX-License-Identifier: AGPL-3.0-only\n// Copyright (c) Stratos Contributors. See LICENSE in the project root.\nclass A {}\n"
DERIVED = ("// SPDX-License-Identifier: GPL-3.0-only\n// Copyright (c) Jellyfin Contributors.\n"
           "// Copyright (c) Stratos Contributors. Modified: test.\n"
           "// Derived from: jellyfin/Emby.Naming/TV/X.cs @ 52a680c\nclass A {}\n")
README = "| Folder | Source | Commit | License | Use |\n|---|---|---|---|---|\n| `jellyfin` | github.com/jellyfin/jellyfin | `52a680c` | GPL | x |\n"
ROW = "| `src/sms/A.cs` | jellyfin/jellyfin | `Emby.Naming/TV/X.cs` | `52a680c` | GPL-3.0-only |\n"
UPSTREAM = "| Our path | Source repo | Source path | Commit | License |\n|---|---|---|---|---|\n"


class CheckHeadersTests(unittest.TestCase):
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
            return ch.check(root)

    def test_good_file_passes(self):
        self.assertEqual(self.run_repo({"src/sms/A.cs": GOOD}), [])

    def test_good_derived_file_with_row_passes(self):
        self.assertEqual(self.run_repo({"src/sms/A.cs": DERIVED}, ROW), [])

    def test_missing_header_fails(self):
        errs = self.run_repo({"src/sms/A.cs": "class A {}\n"})
        self.assertTrue(any("not an SPDX" in e for e in errs), errs)

    def test_wrong_id_fails(self):
        errs = self.run_repo({"src/shared/A.cs": GOOD})
        self.assertTrue(any("requires 'MIT'" in e for e in errs), errs)

    def test_malformed_derived_line_fails(self):
        text = DERIVED.replace("X.cs @ 52a680c", "X.cs (SomeMethod) @ 52a680c")
        errs = self.run_repo({"src/sms/A.cs": text}, ROW)
        self.assertTrue(any("malformed 'Derived from:'" in e for e in errs), errs)

    def test_gpl_in_server_without_derived_fails(self):
        errs = self.run_repo({"src/sms/A.cs": GOOD.replace("AGPL-3.0-only", "GPL-3.0-only")})
        self.assertTrue(any("requires 'AGPL-3.0-only'" in e for e in errs), errs)

    def test_gpl_client_file_passes(self):
        self.assertEqual(self.run_repo({"src/ssm/A.cs": GOOD.replace("AGPL-3.0-only", "GPL-3.0-only")}), [])

    def test_mirrored_template_sources_pass(self):
        source = ("#!/usr/bin/env python3\n# SPDX-License-Identifier: MIT\n"
                  "# Copyright (c) Stratos Contributors. See LICENSE in the project root.\nprint('ok')\n")
        self.assertEqual(self.run_repo({"templates/stratos-plugin-template/scripts/package.py": source}), [])

    def test_missing_row_fails(self):
        errs = self.run_repo({"src/sms/A.cs": DERIVED})
        self.assertTrue(any("no row in UPSTREAM.md" in e for e in errs), errs)

    def test_orphan_row_fails(self):
        errs = self.run_repo({"src/sms/B.cs": GOOD}, ROW)
        self.assertTrue(any("does not exist" in e for e in errs), errs)

    def test_orphan_row_for_file_without_header_fails(self):
        errs = self.run_repo({"src/sms/A.cs": GOOD}, ROW)
        self.assertTrue(any("no 'Derived from:' header" in e for e in errs), errs)

    def test_derived_in_shared_fails(self):
        text = DERIVED.replace("GPL-3.0-only", "MIT")
        errs = self.run_repo({"src/shared/A.cs": text})
        self.assertTrue(any("forbidden" in e for e in errs), errs)

    def test_commit_differs_from_pin_fails(self):
        errs = self.run_repo({"src/sms/A.cs": DERIVED.replace("52a680c", "1111111")},
                             ROW.replace("52a680c", "1111111"))
        self.assertTrue(any("differs from the pin" in e for e in errs), errs)

    def test_source_paths_differ_fails(self):
        errs = self.run_repo({"src/sms/A.cs": DERIVED}, ROW.replace("X.cs", "Y.cs"))
        self.assertTrue(any("source paths differ" in e for e in errs), errs)

    def test_generated_folders_are_skipped(self):
        self.assertEqual(self.run_repo({"src/sms/obj/A.cs": "x\n", "src/ssm/App/Platforms/Desktop/P.cs": "x\n"}), [])

    def test_brace_expansion(self):
        self.assertEqual(ch.expand_braces("t/{A,B}Tests.cs"), ["t/ATests.cs", "t/BTests.cs"])


if __name__ == "__main__":
    unittest.main()
