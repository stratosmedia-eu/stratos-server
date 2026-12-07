#!/usr/bin/env python3
# SPDX-License-Identifier: GPL-3.0-only
# Copyright (c) Stratos Contributors. See LICENSE in the project root.
"""String catalogue gate (I18N-D1.4, src/shared/i18n/README.md).

Checks every language file in src/shared/i18n against the English source (en.json) and en.meta.json:

  1. Same keys as English: none missing, none extra. `$status` is `source` (en) or `machine` / `reviewed`.
  2. Every value is a non-empty string, and it parses as ICU MessageFormat (balanced braces, `other` branch).
  3. Every argument (`{name}`, `{name, plural, ...}`) appears as in English: same names, same kinds, same count.
  4. Plural branches cover the CLDR plural categories of the language (table below); `=N` branches are allowed.
  5. A value whose meta entry sets `lengthLimit` is at most 1.6 times as long as its English text.
  6. terms/<lang>.json has the same term ids as terms/en.json, each with a non-empty value and no ICU syntax.
7. Every error code created in src/sms/Stratos.Core (a string literal in an Error.<Kind>( call, also when the
   literal is on the next line) has an `error.<code>` key in en.json, and every `error.*` key in en.json has a
   code somewhere in src/sms (an error call or a string constant in an *Errors.cs file).

Standard library only. Usage: check.py [repo-root]. Exit status 1 when anything fails.
"""
import json
import re
import sys
from collections import Counter
from pathlib import Path

# CLDR cardinal plural categories per language, from CLDR 46 (the plural rules in the CLDR
# supplemental data). Every plural argument of a language must have all of these branches.
PLURAL_CATEGORIES = {
    "en": ("one", "other"),
    "de": ("one", "other"),
    "es": ("one", "many", "other"),
    "fr": ("one", "many", "other"),
    "it": ("one", "many", "other"),
    "pt-BR": ("one", "many", "other"),
    "hr": ("one", "few", "other"),
    "sl": ("one", "two", "few", "other"),
}
SOURCE = "en"
STATUSES = {"source", "machine", "reviewed"}
MAX_LENGTH_RATIO = 1.6
BRANCHED = {"plural", "select", "selectordinal"}
ARG_NAME = re.compile(r"[A-Za-z_][A-Za-z0-9_]*")
EXACT = re.compile(r"=\d+")
ERROR_CALL = re.compile(
    r'Error\.(?:Validation|NotFound|Conflict|Forbidden|Unauthorized|RateLimited|Unexpected|Unprocessable)\(\s*"([^"]+)"'
)
ERROR_CONST = re.compile(r'const\s+string\s+\w+\s*=\s*"([^"]+)"')
ERROR_PREFIX = "error."


def read_group(text, i):
    """Returns the text inside the brace group starting at text[i] and the index after its closing brace."""
    depth = 0
    start = i
    while i < len(text):
        if text[i] == "{":
            depth += 1
        elif text[i] == "}":
            depth -= 1
            if depth == 0:
                return text[start + 1:i], i + 1
        i += 1
    raise ValueError("unbalanced braces")


def read_branches(rest):
    """Splits `one {...} other {...}` into selectors and bodies."""
    selectors, bodies = [], []
    i = 0
    while True:
        while i < len(rest) and rest[i].isspace():
            i += 1
        if i >= len(rest):
            break
        j = i
        while j < len(rest) and rest[j] != "{" and not rest[j].isspace():
            j += 1
        selector = rest[i:j]
        if not selector:
            raise ValueError("branch without selector")
        i = j
        while i < len(rest) and rest[i].isspace():
            i += 1
        if i >= len(rest) or rest[i] != "{":
            raise ValueError(f"branch {selector!r} has no body")
        body, i = read_group(rest, i)
        selectors.append(selector)
        bodies.append(body)
    if not selectors:
        raise ValueError("no branches")
    return selectors, bodies


def parse_icu(text):
    """Returns (name, kind, selectors) for every argument in the message, nested ones included."""
    args = []
    i = 0
    while i < len(text):
        if text[i] != "{":
            i += 1
            continue
        inner, i = read_group(text, i)
        parts = inner.split(",", 2)
        name = parts[0].strip()
        if not ARG_NAME.fullmatch(name):
            raise ValueError(f"bad argument name {name!r}")
        if len(parts) == 1:
            args.append((name, "simple", ()))
            continue
        kind = parts[1].strip()
        if kind not in BRANCHED:
            args.append((name, kind, ()))
            continue
        selectors, bodies = read_branches(parts[2] if len(parts) == 3 else "")
        if "other" not in selectors:
            raise ValueError(f"{name}: no other branch")
        args.append((name, kind, tuple(selectors)))
        for body in bodies:
            args.extend(parse_icu(body))
    return args


def check_message(lang, key, value, source_args, errors):
    """Checks one value against the English arguments and the plural rules of its language."""
    try:
        args = parse_icu(value)
    except ValueError as error:
        errors.append(f"{lang}: {key}: not valid ICU ({error})")
        return
    if Counter((n, k) for n, k, _ in args) != Counter((n, k) for n, k, _ in source_args):
        errors.append(f"{lang}: {key}: arguments differ from English")
    categories = PLURAL_CATEGORIES.get(lang, ())
    for name, kind, selectors in args:
        if kind != "plural":
            continue
        missing = [c for c in categories if c not in selectors]
        extra = [s for s in selectors if s not in categories and not EXACT.fullmatch(s)]
        if missing:
            errors.append(f"{lang}: {key}: plural {name} lacks {', '.join(missing)}")
        if extra:
            errors.append(f"{lang}: {key}: plural {name} has {', '.join(extra)}, not a {lang} category")


def error_codes(root, errors):
    """Returns ({code: file} for the codes created in Stratos.Core, and every code or constant name in src/sms)."""
    sms = root / "src" / "sms"
    core = sms / "Stratos.Core"
    if not core.is_dir():
        errors.append("src/sms/Stratos.Core: folder not found, error codes cannot be checked")
        return {}, set()
    created, everywhere = {}, set()
    for path in sorted(sms.rglob("*.cs")):
        if {"bin", "obj"} & set(path.parts):
            continue
        text = path.read_text(encoding="utf-8")
        codes = ERROR_CALL.findall(text)
        everywhere.update(codes)
        if path.name.endswith("Errors.cs"):
            everywhere.update(ERROR_CONST.findall(text))
        if path.is_relative_to(core):
            for code in codes:
                created.setdefault(code, path)
    return created, everywhere


def load(path, errors):
    def no_duplicates(pairs):
        # JSON parsers keep the last of two equal keys without a word; a merge that doubles a key would go unseen.
        result = {}
        for key, value in pairs:
            if key in result:
                errors.append(f"{path.name}: {key}: the key appears twice")
            result[key] = value
        return result

    try:
        return json.loads(path.read_text(encoding="utf-8"), object_pairs_hook=no_duplicates)
    except (OSError, ValueError) as error:
        errors.append(f"{path.name}: cannot read as JSON ({error})")
        return None


def check(root):
    base = root / "src" / "shared" / "i18n"
    errors = []
    en = load(base / "en.json", errors)
    meta = load(base / "en.meta.json", errors)
    if en is None or meta is None:
        return errors, {}
    keys = {k for k in en if not k.startswith("$")}
    source_args = {}
    for key in keys:
        try:
            source_args[key] = parse_icu(en[key])
        except ValueError as error:
            errors.append(f"en: {key}: not valid ICU ({error})")
    if set(meta) != keys:
        errors.append(f"en.meta.json: keys differ from en.json (missing {sorted(keys - set(meta))}, extra {sorted(set(meta) - keys)})")
    for key, entry in meta.items():
        if not isinstance(entry, dict) or not str(entry.get("description", "")).strip():
            errors.append(f"en.meta.json: {key}: no description")

    created, everywhere = error_codes(root, errors)
    for code, path in sorted(created.items()):
        if ERROR_PREFIX + code not in keys:
            errors.append(f"en.json: {ERROR_PREFIX}{code}: no English string for the error code created in {path.relative_to(root).as_posix()}")
    for key in sorted(keys):
        if key.startswith(ERROR_PREFIX) and key[len(ERROR_PREFIX):] not in everywhere:
            errors.append(f"en.json: {key}: stale, no error code {key[len(ERROR_PREFIX):]} is created in src/sms")

    summary = {}
    languages = sorted(p for p in base.glob("*.json") if p.name not in ("en.json", "en.meta.json"))
    names = {p.stem for p in languages} | {SOURCE}
    for lang in sorted(set(PLURAL_CATEGORIES) - names):
        errors.append(f"{lang}: language file is missing")
    for lang in sorted(names - set(PLURAL_CATEGORIES)):
        errors.append(f"{lang}: not in PLURAL_CATEGORIES; add its CLDR categories first")

    # Uno's UseLocalization() falls back to the first entry of an app's LocalizationConfiguration.Cultures when the
    # device language is not listed (a Croatian phone showed Spanish, 2026-10-18), so every app lists exactly the
    # catalogue's languages, the source language first.
    for settings in sorted((root / "src").glob("*/*/appsettings.json")):
        try:
            cultures = json.loads(settings.read_text(encoding="utf-8")).get("LocalizationConfiguration", {}).get("Cultures")
        except ValueError as error:
            errors.append(f"{settings.relative_to(root).as_posix()}: cannot read as JSON ({error})")
            continue
        if cultures is None:
            continue
        rel = settings.relative_to(root).as_posix()
        if not cultures or cultures[0] != SOURCE:
            errors.append(f"{rel}: LocalizationConfiguration.Cultures must start with '{SOURCE}' (Uno falls back to the first)")
        if set(cultures) != names:
            errors.append(f"{rel}: LocalizationConfiguration.Cultures {sorted(cultures)} differ from the catalogue languages {sorted(names)}")

    for path in languages:
        lang = path.stem
        data = load(path, errors)
        if data is None:
            continue
        status = data.get("$status")
        if status not in STATUSES - {"source"}:
            errors.append(f"{lang}: $status must be machine or reviewed, found {status!r}")
        values = {k for k in data if not k.startswith("$")}
        for key in sorted(keys - values):
            errors.append(f"{lang}: {key}: missing")
        for key in sorted(values - keys):
            errors.append(f"{lang}: {key}: not in English")
        for key in sorted(keys & values):
            value = data[key]
            if not isinstance(value, str) or not value.strip():
                errors.append(f"{lang}: {key}: empty or not text")
                continue
            check_message(lang, key, value, source_args[key], errors)
            limit = meta.get(key, {}).get("lengthLimit")
            if limit and len(value) > MAX_LENGTH_RATIO * len(en[key]):
                errors.append(f"{lang}: {key}: {len(value)} characters, over {MAX_LENGTH_RATIO} x English")
        summary[lang] = (status, len(keys & values))

    terms_dir = base / "terms"
    terms_en = load(terms_dir / "en.json", errors) or {}
    term_ids = {k for k in terms_en if not k.startswith("$")}
    for path in sorted(terms_dir.glob("*.json")):
        data = load(path, errors)
        if data is None:
            continue
        ids = {k for k in data if not k.startswith("$")}
        if ids != term_ids:
            errors.append(f"terms/{path.name}: term ids differ from terms/en.json")
        for key in sorted(ids):
            value = data[key]
            if not isinstance(value, str) or not value.strip() or "{" in value or "}" in value:
                errors.append(f"terms/{path.name}: {key}: empty, not text, or contains ICU syntax")
    return errors, summary


def main(argv):
    root = Path(argv[1]) if len(argv) > 1 else Path(__file__).resolve().parents[2]
    errors, summary = check(root)
    for lang, (status, count) in summary.items():
        print(f"{lang}: {count} keys, status {status}")
    for error in errors:
        print(f"ERROR {error}", file=sys.stderr)
    if errors:
        print(f"{len(errors)} problem(s)", file=sys.stderr)
        return 1
    print("check.py: all languages pass")
    return 0


if __name__ == "__main__":
    sys.exit(main(sys.argv))
