<!-- SPDX-License-Identifier: MIT -->
<!-- Copyright (c) Stratos Contributors. See LICENSE in the project root. -->

# Stratos design tokens (`src/shared/design-tokens`)

One source for every colour, spacing step, shape, layout size, type level and motion token of every Stratos
interface (CLI-UI-01.1). The values come from [DESIGN.md](../../../DESIGN.md) ("Color Palette", "Default look:
Stratos Cinema" / "Cinema tokens", "Typography", "Spacing", "Motion"). DESIGN.md decides; this file is its
machine-readable form.

| File | What it is |
|------|-----------|
| `tokens.json` | The source. Edit only this. |
| `css/stratos-tokens.css` | Generated CSS custom properties for SMP-TV Web (TVW-03.3). Dark on `:root`, light under `:root[data-theme="light"]`; every dimension is `calc(<px> * var(--stratos-scale))`, so a TV sets `--stratos-scale: 1.5`. |
| `../../client-libs/Stratos.Client.UI/Theming/Generated/*.g.cs` | Generated C# for Uno: key constants, the token catalogue, the resource dictionaries and the Uno Material overrides. |

## Change a token

```bash
python3 -I scripts/design-tokens/generate.py
```

Commit the JSON and the generated files together. CI runs the generator with `--check` and fails when a generated file
differs from what the JSON produces. The generator also checks the contrast pairs listed under `color.contrast`
(the three DESIGN.md quotes) and fails below the minimum.

## Groups

- **color.themes**: the palette, the same names in `dark` and `light`. Dark is DESIGN.md's table plus the digest's
  `bg-elevated`, `text-tertiary`, accent hover/active and the system colours.
- **color.derived**: Cinema colour tokens defined by another token and an alpha (`divider` = `text-secondary` at 12 %).
  `derived-light` overrides one for the light theme.
- **color.media**, **color.product**: the same in both themes. Product colours are for icons and branding only.
- **material**: which Stratos colour each Uno Material colour role takes. Views never name a Material colour.
- **spacing**, **shape**, **layout**, **focus**: logical units before the TV scale factor. `full` is half the height
  (a radius of 9999 that the control clamps).
- **type**: sp, weight, tracking (em). `semantic` names the Uno semantic typography keys (Material 3 type scale) that
  take the level, so views use `DisplayLarge`, `BodyMedium`, … and a theme switch never touches them. Levels with
  `basedOn` are Stratos styles (`StratosTitleEmphasized`, …).
- **motion**: springs (damping ratio, stiffness) with the DESIGN.md fallback durations.
- **tv**: the TV scale factor (CLI-UI-01.3) and the text-scale cap on TVs (CLI-UI-01.5).

## Values DESIGN.md does not fix

These are proposals from CLI-UI-01, to be confirmed by the owner (BRD) when the light theme or the springs are designed:

- **Light theme** beyond DESIGN.md's five values: `bg-elevated`, `text-tertiary`, a darker accent (`#0077B6`, so that
  white text on it reaches 4.87:1) and darker system colours; `on-accent` is white in light.
- **Springs**: the Material 3 "standard" motion scheme (spatial damping 0.9 with stiffness 1400 / 700 / 300; effects
  damping 1.0, which never overshoots, with stiffness 3800 / 1600). The fallback durations are DESIGN.md's.
- **Type levels** not in DESIGN.md's table (Subtitle, Overline from the design-system digest) and the emphasized
  styles (26 / 22 / 16 sp, Bold).
- **Contrast**: `text-secondary` on `bg-tertiary` computes to 6.55:1 with the WCAG formula; DESIGN.md quotes 6.6:1.
  The check allows one step of the quoted decimal.
