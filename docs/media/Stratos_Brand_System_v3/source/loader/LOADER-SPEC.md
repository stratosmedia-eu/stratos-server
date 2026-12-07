# Stratos loader

The planet stays centered while the moon carries a short fading trail clockwise around it. The thin rim and blue gradient echo the v3 outline icons. The large drawing adds a low-opacity halo. The compact drawing uses a heavier rim and a proportionally larger moon and trail.

## Geometry and backgrounds

| Master | Slot (Flutter dp / web CSS px) | ViewBox center | Planet / orbit / moon radius | Rim / trail stroke |
|---|---:|---:|---:|---:|
| `loader-large-dark.svg`, `loader-large-light.svg` | 112 default, 96–128 | 56, 56 | 20 / 34 / 5.5 | 1.75 / 3.5 |
| `loader-small-dark.svg`, `loader-small-light.svg` | 24 default, 20–24 | 12, 12 | 4.4 / 8.5 / 1.9 | 1.15 / 1.7 |
| `loader-video.svg` | 112 default, 96–128 | 56, 56 | 20 / 34 / 5.5 | 1.75 / 3.5 |

Geometry and strokes are in viewBox units, numerically equal to dp or CSS px at the default sizes. Keep the slot square and scale the chosen master uniformly. Use the large master on splash and page loads and the small master in buttons, rows and chips. On video, use the video master regardless of theme. Its circular navy backing has radius 49 and 94% fill opacity, with a 1-unit sky-blue edge at 24%. The dark and light theme masters have transparent backgrounds, previewed on brand navy and `#F5F7FC` respectively. The latter is a preview surface.

The SVGs identify the pivot with `data-origin-x` and `data-origin-y`. The stationary groups are `planet` and `ring` (the planet rim). The moving `orbit` group contains `trail` and `moon`. Prefix all IDs and URL references per inline instance, or reuse uniquely named shared definitions.

## Brand v3 palette and fades

| Brand v3 palette role | Hex | Loader use |
|---|---|---|
| Navy | `#0B1E4D` | Default preview surface and video backing |
| Gradient start (sky blue) | `#38BDF8` | Large dark/video body highlight, halo, dark/video rim, moon and trail |
| Gradient midpoint (blue) | `#2563EB` | Body at 43%, and the body gradient start in small and light masters |
| Gradient end (deep blue) | `#1D4ED8` | Body shade, light rim, moon and trail |

The rim opacity is 85% on dark/video and 75% on light. The large halo is a radius-31 radial gradient with sky blue at 16% opacity on dark/video and 9% on light through radius 0.64 of the gradient, fading to 0 at radius 1. The moon is fully opaque. SVG gradients contain the soft shading.

The trail spans 78° behind the moon, from 282° to 360° in the resting pose, with angles measured clockwise from 12 o'clock. Its centerline is about 46.3 units long on large/video and 11.6 units on small. Round the stroke caps. The gradient runs along the chord from the tail to the moon center. Offsets below are positions along that gradient.

| Drawing | Gradient offsets | Opacities |
|---|---|---|
| Large / video | 0, .30, .67, 1 | 0, .18, .48, .78 |
| Small | 0, .28, .65, 1 | 0, .24, .52, .86 |

## Motion and visibility

Clockwise rotation takes **1600 ms**. The far side is at 12 o'clock and the near side at 6 o'clock. The two half-turns share endpoint speeds at 180° and at the 360°/0° seam.

| Loop segment | Angle | Timing function |
|---|---|---|
| 0–50% (0–800 ms) | 0° → 180° | `cubic-bezier(.3333, .1833, .6667, .5167)` |
| 50–100% (800–1600 ms) | 180° → 360° | `cubic-bezier(.3333, .4833, .6667, .8167)` |

For system reduced motion, use the same curves and a **4000 ms** orbit. Keep the planet, rim and backing still in both modes.

Start a 300 ms reveal timer when work begins. If work ends during the wait, cancel the timer. At the reveal, fade the whole indicator from 0 to 1 over 150 ms with `cubic-bezier(.2, 0, 0, 1)`. When work completes after reveal, fade the current opacity to 0 over 150 ms with `cubic-bezier(.4, 0, 1, 1)`, then remove the visual and stop its ticker. If another load begins during exit, keep one indicator and reverse toward full opacity once the new load qualifies for reveal.

## Optional determinate progress

Use this mode only when the operation supplies a meaningful fraction. Clamp finite progress to 0–1. Hold the planet fixed and draw a 23%-opacity orbit track in the moon color at the trail's stroke width. Replace the short fade with a solid arc at that same width. The fill grows clockwise from 12 o'clock to `360° × progress`, with the moon at its leading edge. At 0% show the track and planet alone. At 100% show a closed ring and hide the moon. Reuse the same reveal and exit timing. Apply progress updates directly at the time they arrive, including in reduced motion. Missing or nonfinite progress uses the indeterminate orbit.

The [preview](loader-preview.html) shows both theme sizes, the video backing on original bright and dark illustrations, a forced 4-second orbit, and keyboard-selectable determinate samples at 0%, 25%, 50%, 75% and 100%. It also honors the system reduced-motion preference for the regular samples.

## Flutter implementation

Use a `CustomPainter` and an `AnimationController` with `repeat()`. Draw the stationary layers with the chosen master geometry and cache the static paths and gradient shaders by size and variant. Use `repaint: controller` for the indeterminate painter to avoid rebuilding or relaying out widgets each frame. Map the controller fraction through the matching half-turn curve and rotate the canvas once around the marked center for the moon and trail. Convert the SVG gradient endpoints to canvas coordinates with the same slot scale. Use the platform reduced-motion setting, dispose the timer and controller with the widget, and apply the reveal/exit fade on the whole indicator. In determinate mode, rebuild the arc only on a progress update. Expose localized loading semantics and the fraction when available.

## Smart-TV web implementation

Use inline SVG with one CSS keyframe animation on the orbit group, setting its origin to the marked viewBox center. The preview contains the reference keyframes. Animate only the orbit transform and the containing element's opacity during reveal and exit. Keep the SVG's gradients, stroke geometry and layout stable during the loop. Honor `prefers-reduced-motion` and a host accessibility preference if available. If a target engine places the SVG transform origin incorrectly, rotate a full-size absolutely positioned HTML wrapper containing a same-viewBox SVG with just the trail and moon. The wrapper's `50% 50%` origin matches the stationary SVG beneath it. In determinate mode update the arc or dash length only when the progress value changes. Expose a single localized loading status or progressbar with the current value.
