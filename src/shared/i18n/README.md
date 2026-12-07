<!-- SPDX-License-Identifier: MIT -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos strings (`src/shared/i18n`)

> **Draft (I18N-D1).** This is the first version of the string catalogue. I18N-01 adopts it or converts it
> (generators for Uno resources and TV Web). Until then the files are the source of truth for wording only.

English is the one source. Every other language is a machine translation of it, marked as such, until a named
person has read it. Croatian is read by the owner first.

## Files

| File | What it is |
|------|-----------|
| `en.json` | The source: every user-visible string, with `"$status": "source"`. |
| `en.meta.json` | One entry per key in `en.json`: `description` (where it shows, for translators) and optionally `lengthLimit: true` (a button or a TV label, which must stay short). |
| `<bcp47>.json` | One language file with the same keys as `en.json` and `"$status": "machine"` (or `"reviewed"`). Current: `hr`, `de`, `es`, `fr`, `it`, `sl`, `pt-BR`. |
| `terms/en.json` | The GLOSSARY words the strings use (server, library, root, profile, stream limit, sign-in, …). |
| `terms/<bcp47>.json` | The one translation of each term in that language. Written before the language file; the language file must use these words. Lower-case in the language files, because they are used inside sentences. |

Keys are flat and camelCase: `<app|common>.<screen>.<element>`, for example `ssm.setup.admin.title` or
`common.action.save`. Error codes are `error.<code>`, one per error code of `Stratos.Core`, for example
`error.library.notFound`. Keys starting with `$` are metadata, not strings.

## Message format

Values are ICU MessageFormat:

- named placeholders: `{code}`, `{time}`, `{scanned}` (the name is part of the contract, never translated);
- plurals: `{count, plural, one {# item} other {# items}}`. Every plural branch set must cover the CLDR categories of
  the language (see `scripts/i18n/check.py`, table `PLURAL_CATEGORIES`): `en` one/other; `de` one/other; `es`, `fr`,
  `it`, `pt-BR` one/many/other; `hr` one/few/other; `sl` one/two/few/other.

## Status rule

| Status | Meaning | Where it may appear |
|--------|---------|---------------------|
| `source` | English, the source. | `en.json`, `terms/en.json` only. |
| `machine` | Written by a model from the English and the meta descriptions. Nobody has checked the wording. | Every other language. The picker shows "machine translated" next to it (I18N-02). |
| `reviewed` | A named person read the file. Set only by the reviewer, in the same commit that records who. | Nowhere yet. |

No language becomes `reviewed` until a person reads it. Corrections from users flip a string to `reviewed` only
once accepted.

## Checks

`python3 scripts/i18n/check.py` (standard library only) checks every language against `en.json`:

1. the same keys as English, none missing or extra; `$status` is valid;
2. every value is non-empty and parses as ICU;
3. every placeholder and plural argument has the same name and kind as in English;
4. plural branches cover the CLDR categories of the language;
5. a value with `lengthLimit` in `en.meta.json` is at most 1.6 times as long as its English text;
6. `terms/<bcp47>.json` has the same term ids as `terms/en.json`.

It exits with status 1 and prints one line per problem. CI does not run it yet; I18N-01 adds it to CI.

## Adding a language

1. Add the language to `PLURAL_CATEGORIES` in `scripts/i18n/check.py`, with its CLDR cardinal categories (the
   comment there names the CLDR version).
2. Write `terms/<bcp47>.json` first, with `"$status": "machine"`, one translation per term id in `terms/en.json`.
3. Write `<bcp47>.json` from `en.json` and `en.meta.json`, with the same keys and `"$status": "machine"`, following
   the term file.
4. Run `scripts/i18n/check.py` until it passes.

## Limits of this draft

- The numbers in some English texts are fixed (`error.pin.invalid`: 4 to 8 digits; `error.account.maxConcurrentStreamsInvalid`:
  0 means no limit). They follow the server's rules today; I18N-01 or the server should pass them as placeholders.
- Length limits apply only where `lengthLimit` is set in `en.meta.json`. Four-letter English labels were not given the
  flag, because no translation fits 1.6 times that length. The report of I18N-D1 lists them.
