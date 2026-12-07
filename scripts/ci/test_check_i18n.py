#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""Tests for scripts/i18n/check.py (I18N-D2). Run: python3 -I scripts/ci/test_check_i18n.py

Every test builds a small string catalogue and a small Stratos.Core in a temporary folder; the real files in
src/shared/i18n are never read or written.
"""
import importlib.util
import json
import tempfile
import unittest
from pathlib import Path

spec = importlib.util.spec_from_file_location(
    "check_i18n", Path(__file__).resolve().parents[1] / "i18n" / "check.py"
)
ci = importlib.util.module_from_spec(spec)
spec.loader.exec_module(ci)

EN = {
    "$status": "source",
    "app.greeting": "Hello {name}",
    "app.count": "{count, plural, one {# item} other {# items}}",
    "error.profile.nameTaken": "Another profile already has this name.",
    "error.storage.offline": "The storage cannot be reached.",
    "error.server.unexpected": "The server could not complete the request.",
}

CORE_ERRORS = '''// SPDX-License-Identifier: GPL-3.0-only
namespace Stratos.Core.Sample;

public static class SampleErrors
{
    public const string OfflineCode = "storage.offline";

    public static Error NameTaken { get; } = Error.Conflict(
        "profile.nameTaken",
        "Another profile already has this name.");
}
'''

SERVER_HANDLER = '''// SPDX-License-Identifier: GPL-3.0-only
namespace Stratos.MediaServer.Sample;

public static class SampleHandler
{
    public static Error Failed() => Error.Unexpected("server.unexpected", "The server could not complete the request.");
}
'''


def write_json(path, data):
    path.parent.mkdir(parents=True, exist_ok=True)
    path.write_text(json.dumps(data, ensure_ascii=False, indent=2), encoding="utf-8")


def language_file(lang):
    """Returns the values of one language file: English texts, and a plural with every CLDR category of the language."""
    categories = ci.PLURAL_CATEGORIES[lang]
    data = {"$status": "machine"}
    data.update({k: v for k, v in EN.items() if k != "$status"})
    data["app.count"] = "{count, plural, " + " ".join(f"{c} {{# x}}" for c in categories) + "}"
    return data


class CheckI18nTests(unittest.TestCase):
    def setUp(self):
        self._tmp = tempfile.TemporaryDirectory()
        self.root = Path(self._tmp.name)
        base = self.root / "src" / "shared" / "i18n"
        write_json(base / "en.json", EN)
        write_json(
            base / "en.meta.json",
            {
                "app.greeting": {"description": "Greeting on the home screen.", "lengthLimit": True},
                "app.count": {"description": "Number of items."},
                "error.profile.nameTaken": {"description": "Profile name already used."},
                "error.storage.offline": {"description": "Storage unreachable."},
                "error.server.unexpected": {"description": "Unexpected server failure."},
            },
        )
        write_json(base / "terms" / "en.json", {"$status": "source", "server": "server"})
        for lang in ci.PLURAL_CATEGORIES:
            if lang == "en":
                continue
            write_json(base / f"{lang}.json", language_file(lang))
            write_json(base / "terms" / f"{lang}.json", {"$status": "machine", "server": "server"})
        (self.root / "src" / "sms" / "Stratos.Core" / "Sample").mkdir(parents=True)
        self.core_file = self.root / "src" / "sms" / "Stratos.Core" / "Sample" / "SampleErrors.cs"
        self.core_file.write_text(CORE_ERRORS, encoding="utf-8")
        handler = self.root / "src" / "sms" / "Stratos.MediaServer" / "Sample" / "SampleHandler.cs"
        handler.parent.mkdir(parents=True)
        handler.write_text(SERVER_HANDLER, encoding="utf-8")

    def tearDown(self):
        self._tmp.cleanup()

    def base(self):
        return self.root / "src" / "shared" / "i18n"

    def edit(self, relative, changes):
        """Changes some keys of one JSON file of the fixture; a value of None removes the key."""
        path = self.base() / relative
        data = json.loads(path.read_text(encoding="utf-8"))
        for key, value in changes.items():
            if value is None:
                del data[key]
            else:
                data[key] = value
        write_json(path, data)

    def run_check(self):
        errors, _ = ci.check(self.root)
        return errors

    def assert_reported(self, errors, fragment):
        self.assertTrue(any(fragment in e for e in errors), f"expected {fragment!r} in {errors}")

    def test_passing_set_has_no_errors(self):
        """A catalogue whose error codes all have keys, and whose strings follow every rule, passes."""
        self.assertEqual(self.run_check(), [])

    def test_duplicate_key_is_reported(self):
        """A key written twice in one file (as a merge can leave it) is reported, although JSON would keep one silently."""
        path = self.base() / "de.json"
        text = path.read_text(encoding="utf-8").rstrip().rstrip("}")
        path.write_text(text + ',\n  "app.greeting": "Hallo {name}"\n}\n', encoding="utf-8")
        self.assert_reported(self.run_check(), "de.json: app.greeting: the key appears twice")

    def test_missing_key_is_reported(self):
        """A key that English has and a language lacks is reported with its language and key."""
        self.edit("de.json", {"app.greeting": None})
        self.assert_reported(self.run_check(), "de: app.greeting: missing")

    def test_placeholder_changed_is_reported(self):
        """A translation that renames a placeholder is reported as different from English."""
        self.edit("de.json", {"app.greeting": "Hallo {nme}"})
        self.assert_reported(self.run_check(), "de: app.greeting: arguments differ from English")

    def test_plural_branch_missing_is_reported(self):
        """A plural without the CLDR category `one` of German is reported."""
        self.edit("de.json", {"app.count": "{count, plural, other {# Elemente}}"})
        self.assert_reported(self.run_check(), "de: app.count: plural count lacks one")

    def test_empty_value_is_reported(self):
        """An empty translation is reported as empty."""
        self.edit("de.json", {"app.greeting": "   "})
        self.assert_reported(self.run_check(), "de: app.greeting: empty or not text")

    def test_value_over_length_limit_is_reported(self):
        """A value with lengthLimit that is longer than 1.6 times the English text is reported."""
        self.edit("de.json", {"app.greeting": "Hallo {name}, willkommen zu Hause und viel Spaß!"})
        self.assert_reported(self.run_check(), "de: app.greeting: 4")
        self.assert_reported(self.run_check(), "characters, over 1.6 x English")

    def test_error_code_without_key_is_reported(self):
        """A new error code in Stratos.Core with no error.<code> key names the code and its file."""
        self.core_file.write_text(
            CORE_ERRORS.replace(
                "    public static Error NameTaken",
                '    public static Error NewThing { get; } = Error.Validation(\n        "profile.newThing",\n        "New.");\n\n    public static Error NameTaken',
            ),
            encoding="utf-8",
        )
        errors = self.run_check()
        self.assert_reported(errors, "en.json: error.profile.newThing: no English string")
        self.assert_reported(errors, "SampleErrors.cs")

    def test_stale_error_key_is_reported(self):
        """An error.* key with no error code created anywhere in src/sms is reported as stale."""
        self.edit("en.json", {"error.profile.gone": "This profile is gone."})
        self.assert_reported(self.run_check(), "en.json: error.profile.gone: stale")

    def test_error_code_created_outside_core_keeps_its_key(self):
        """A key whose code is created in another src/sms project is not stale (server.unexpected)."""
        self.assertFalse(any("server.unexpected" in e for e in self.run_check()))

    def test_error_code_from_constant_keeps_its_key(self):
        """A key whose code is a string constant in an *Errors.cs file is not stale (storage.offline)."""
        self.assertFalse(any("storage.offline" in e for e in self.run_check()))


if __name__ == "__main__":
    unittest.main()
