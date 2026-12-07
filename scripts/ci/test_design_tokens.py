#!/usr/bin/env python3
# SPDX-License-Identifier: MIT
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""Tests for scripts/design-tokens/generate.py (CLI-UI-01.1). Run: python3 -I scripts/ci/test_design_tokens.py

Most tests copy the real token source into a temporary folder and change it there; the repository is only read.
"""
import contextlib
import importlib.util
import io
import json
import shutil
import tempfile
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
spec = importlib.util.spec_from_file_location("generate_tokens", ROOT / "scripts" / "design-tokens" / "generate.py")
gen = importlib.util.module_from_spec(spec)
spec.loader.exec_module(gen)


class TempRepo:
    """A temporary repository root holding a copy of tokens.json."""

    def __enter__(self):
        self._dir = tempfile.TemporaryDirectory()
        self.root = Path(self._dir.name)
        (self.root / gen.SOURCE).parent.mkdir(parents=True)
        shutil.copy(ROOT / gen.SOURCE, self.root / gen.SOURCE)
        return self

    def __exit__(self, *exc):
        self._dir.cleanup()

    def edit(self, change):
        path = self.root / gen.SOURCE
        tokens = json.loads(path.read_text(encoding="utf-8"))
        change(tokens)
        path.write_text(json.dumps(tokens), encoding="utf-8")

    def run(self, *args):
        with contextlib.redirect_stdout(io.StringIO()), contextlib.redirect_stderr(io.StringIO()) as err:
            code = gen.main([*args, str(self.root)])
        return code, err.getvalue()


class GeneratedFilesTests(unittest.TestCase):
    def test_committed_files_are_current(self):
        """The generated files in the repository match the token source (the CI check)."""
        files, _ = gen.generate(ROOT)
        for rel, text in files.items():
            self.assertEqual((ROOT / rel).read_text(encoding="utf-8"), text, f"{rel} is stale")

    def test_check_fails_when_a_generated_file_is_missing_then_passes_after_generating(self):
        with TempRepo() as repo:
            self.assertEqual(repo.run("--check")[0], 1)
            self.assertEqual(repo.run()[0], 0)
            self.assertEqual(repo.run("--check")[0], 0)

    def test_check_fails_after_a_token_changes(self):
        with TempRepo() as repo:
            repo.run()
            repo.edit(lambda t: t["spacing"].update({"4": 18}))
            code, err = repo.run("--check")
            self.assertEqual(code, 1)
            self.assertIn("out of date", err)


class ContentTests(unittest.TestCase):
    def setUp(self):
        self.files, self.contrast = gen.generate(ROOT)
        self.cs_tokens = self.files[gen.CS_TOKENS]
        self.cs_resources = self.files[gen.CS_RESOURCES]
        self.css = self.files[gen.CSS]

    def test_design_md_palette_and_cinema_tokens_are_in_every_output(self):
        for text in ("#FF0A0A0F", "#FF00A8FF", '"StratosBgPrimary"', '"StratosFocusRingColor"'):
            self.assertIn(text, self.cs_tokens + self.cs_resources)
        self.assertIn("--stratos-bg-primary: #0A0A0F;", self.css)
        self.assertIn("--stratos-shape-poster-focused: calc(16px * var(--stratos-scale));", self.css)
        self.assertIn("--stratos-type-hero-size: calc(44px * var(--stratos-scale));", self.css)

    def test_derived_colours_carry_their_alpha(self):
        # divider: text-secondary #A0A0B8 at 12% -> alpha 0x1F.
        self.assertIn('"StratosDivider", "#1FA0A0B8"', self.cs_resources)
        self.assertIn("--stratos-scrim-end: rgb(10 10 15 / 0.95);", self.css)

    def test_semantic_typography_keys_take_the_stratos_scale(self):
        self.assertIn('this["DisplayLargeFontSize"] = 44d * scale;', self.cs_resources)
        self.assertIn('this["BodyMediumFontSize"] = 14d * scale;', self.cs_resources)
        self.assertNotIn('"Material', self.cs_resources)

    def test_springs_have_fallback_durations(self):
        self.assertIn("SpatialFast { get; } = new(0.9d, 1400d, 100);", self.cs_tokens)
        self.assertIn("--stratos-motion-spatial-slow: 300ms;", self.css)

    def test_design_md_contrast_pairs_are_reported(self):
        self.assertTrue(any(line.startswith("dark: text-primary on bg-primary 17.") for line in self.contrast))


class ValidationTests(unittest.TestCase):
    def test_low_contrast_fails(self):
        with TempRepo() as repo:
            repo.edit(lambda t: t["color"]["themes"]["dark"].update({"text-primary": "#202020"}))
            code, err = repo.run()
            self.assertEqual(code, 1)
            self.assertIn("contrast below its minimum", err)

    def test_unknown_reference_fails(self):
        with TempRepo() as repo:
            repo.edit(lambda t: t["color"]["derived"].update({"divider": {"ref": "nope"}}))
            self.assertEqual(repo.run()[0], 1)

    def test_theme_with_different_tokens_fails(self):
        with TempRepo() as repo:
            repo.edit(lambda t: t["color"]["themes"]["light"].pop("info"))
            self.assertEqual(repo.run()[0], 1)

    def test_semantic_key_mapped_twice_fails(self):
        with TempRepo() as repo:
            repo.edit(lambda t: t["type"]["body"]["semantic"].append("DisplayLarge"))
            code, err = repo.run()
            self.assertEqual(code, 1)
            self.assertIn("DisplayLarge", err)

    def test_bad_colour_fails(self):
        with TempRepo() as repo:
            repo.edit(lambda t: t["color"]["media"].update({"video": "red"}))
            self.assertEqual(repo.run()[0], 1)


if __name__ == "__main__":
    unittest.main()
