# Surface Thumbnails

> Working document — the Surfaces tab shows each surface as a thumbnail of its first image, animated, with a detailed
> tooltip, instead of a plain `1 · 3.0` text button.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The Surfaces global effect (`workfiles/20261106-surface-cascade.md`) lists its surfaces in its options as text buttons —
`1 · 3.0`, the surface's number and its duration (`MainForm.ShowSurfaceOptions`, one `CheckBox` in button appearance per
surface in `_surfaceStrip`). Too plain: nothing tells two surfaces apart but their number.

Goals:

- Each surface shown as an **option thumbnail** — the 56 × 40 box of the Format tab's thumbnails
  (`ThumbnailStrip.EffectBox`), `1 · 3.0 s` below it — showing a preview of the surface's **first image**.
- That preview **animated** for a content that plays, at an **interval chosen in a menu**: 0.10, 0.25, 0.50 or 1.00 s,
  or **not animated**.
- A **detailed tooltip** on each thumbnail.

Out of scope: naming surfaces, reordering them by drag (◀ ▶ stay the way), rendering the whole surface's grid.

Relevant code:

| Piece | Where |
|---|---|
| The surface buttons, built and refreshed | `UI/MainForm.Surfaces.cs` — `ShowSurfaceOptions`, `_surfaceStrip` |
| A waiting surface | `UI/GridHistory.cs` — `SurfaceState` (`Cells`, `Layout`, `Layers`, `GridBackground`, `Duration`) |
| The active surface | The live grid — `GridPreview.Images` |
| Option thumbnails | `UI/ThumbnailStrip.cs` (`EffectBox`, `PaintThumbnail`), `UI/FormatStrip.cs` |
| A page of a content | `Composition/PageSource.cs` — `PageAt(time)`, `Render(page)`; `SourceImage.StartPage`, `PlayedFrom`, `LoopLength`, `ContentTime` |
| A precedent: static thumbnails cached per image | `UI/MainForm.Layers.cs` — `_layerThumbnails`, `Thumbnail(Bitmap)` |

---

## The Surface Strip

- `_surfaceStrip`'s button-like checkboxes are replaced by one `ThumbnailStrip` of surfaces (`SurfaceStrip`), one item
  per surface, in the surfaces' order — the active one **pressed**, a click making it active (`SwitchSurface`), disabled
  while exporting, as today.
- Each item: the preview in the 56 × 40 box, its caption below — `1 · 3.0 s`, the surface's number and its duration as
  the schedule gives it (Auto resolved), the existing `MainSurfaceButton` text.
- The options toolbar keeps its height: every strip of option thumbnails has that box (RULES.md § Options Toolbar).

## The Preview

- **The first image** of a surface: the content of its first cell in cell order holding one *(see Open Questions: an
  empty first cell, a surface without cells)*.
- Drawn **fitted whole** in the box *(see Open Questions: with its look or raw)*, over the box's background.
- A still: one picture. A content that plays: its frames from its **starting point**, round its **played part** (trim
  and speed: `SourceImage.ContentTime`), looping.
- Built **off the UI thread**, kept per image and look, released with the image (`ReleaseLeavingImage`'s route); the
  active surface's preview follows the live grid's first image.

## Animation

- An **interval** — 0.10, 0.25, 0.50, 1.00 s — or **Not animated**: every animated preview shows its next frame at that
  interval, all on **one timer**; Not animated shows the starting point only.
- Chosen in a **menu** *(see Open Questions: which menu, the default, remembered or not)*.
- The timer runs only while the Surfaces tab shows and some preview plays; nothing is decoded per tick past what was built.

## Tooltip

Each thumbnail's tooltip *(contents to confirm, see Open Questions)*:

```
Surface 2 · 4.5 s (Auto)
4 images · Grid 2 × 2
Cascade on · 2 layers · Grid background on
```

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| The first image of a surface: first cell holding a content, the fallbacks | `tests/…/SurfacePreviewTests.cs` | Create |
| A preview's frame at a tick: starting point, trim, speed, loop | `tests/…/SurfacePreviewTests.cs` | Create |
| The tooltip's lines from a `SurfaceState` | `tests/…/SurfacePreviewTests.cs` | Create |

---

## Open Questions

- [ ] Which menu holds the interval: the ⚙ menu (an app setting, remembered), a right-click on the surface strip (remembered or not), or a ▾ button in the Surfaces options?
- [ ] The default interval: 0.25 s, 0.50 s, or Not animated?
- [ ] The first image: drawn with its cell's look (crop, turn, colors…) or raw as loaded?
- [ ] A first cell empty: the first cell holding a content, or a blank box?
- [ ] A surface without a cell image: its first layer, its Grid background image, or a placeholder (empty box)?
- [ ] A text or a PDF first: its first page as a still, or its pages animated too?
- [ ] The tooltip: the lines above (number, duration and Auto, image count, layout, Cascade, layers, Grid background) — anything to add or remove?

---

## Design Iterations

### Iteration 1 — 2026-11-20

Scoping answered: the preview is the surface's **first image**, **animated** at an interval chosen in a menu (0.10 /
0.25 / 0.50 / 1.00 s, or not animated); the thumbnail is an **option thumbnail** (56 × 40, caption below); a **detailed
tooltip** is added; nothing else changes in the tab. Exploration (one direct pass, the subject declared simple): the
strip is built in `ShowSurfaceOptions`; a content's frame comes from `PageSource.PageAt` / `Render`.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| README | | | |
| SHORTCUTS | | | |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Does the first image's preview move? | Animated every 0.10 / 0.25 / 0.50 / 1.00 s, chosen in a menu; the menu also offers not animating | 2026-11-20 |
| 2 | The thumbnail's shape? | An option thumbnail (56 × 40, caption below) | 2026-11-20 |
| 3 | Beyond the preview, what is too plain? | A detailed tooltip | 2026-11-20 |
| 4 | Simple or tricky? | Simple — one scout pass | 2026-11-20 |
| 5 | The open questions (menu, default, look, fallbacks, texts, tooltip) | | |

---

*Last updated: 2026-11-20*
