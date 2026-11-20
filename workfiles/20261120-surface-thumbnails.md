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

- **The first image** of a surface: the content of its first cell in cell order **holding one** — an empty first cell
  skipped; no cell holding a content (the layers and the Grid background's image never count): an **empty box**.
- Drawn **with its cell's look minus the Background**, as a cell copy draws it (`Compositor.DrawCell`, the route of
  `Composition/CellCopy.Render`) — crop, turn, colors, blur… — then **fitted whole** in the box, over the box's
  background.
- A still: one picture. A content that plays: its frames from its **starting point**, round its **played part** (trim
  and speed: `SourceImage.ContentTime`), looping. A text or a PDF **as in the grid**: its pages turning when they turn in
  its cell (`SourceImage.Plays`), else its page shown; a frozen content its frozen frame.
- Built **off the UI thread**, kept per image and look, released with the image (`ReleaseLeavingImage`'s route); the
  active surface's preview follows the live grid's first image.

## Animation

- An **interval** — 0.10, 0.25, 0.50, 1.00 s — or **Not animated**: every animated preview shows its next frame at that
  interval, all on **one timer**; Not animated shows the starting point only.
- Chosen in the **context menu of the surface strip** (a right click on a thumbnail or between them): the five values,
  the one in force checked — values of a submenu, no icon (RULES.md § Icons).
- **0.25 s by default**, an **app setting** remembered between sessions (`AppSettings.SurfacePreviewInterval`,
  `settings.json`); out of the undo history, untouched by the Resets and *Clear all*.
- The timer runs only while the Surfaces tab shows and some preview plays; nothing is decoded per tick past what was built.

## Tooltip

Each thumbnail's tooltip, its lines in the UI language (`Strings.resx` and `Strings.fr.resx`), each part left out when
it does not apply:

```
Surface 2 · 4.5 s (Auto)
4 images · Grid 2 × 2
Cascade · Borders · Seams · Grid background · 2 layers
beach.jpg, clip.mp4, logo.png +1
```

- Line 1: its number, its duration as the schedule gives it, `(Auto)` while Auto.
- Line 2: the count of its cells holding a content, its layout's name.
- Line 3: the global effects of its own that are **on** — Cascade, Borders, Seams, Grid background — then its layers'
  count (its own, the multi-surface ones aside); the line left out when none.
- Line 4: the file names of its cell contents in cell order, the first three, `+N` for the rest; a content without a
  file (a paste, a text) named as its cell names it elsewhere; left out without a content.
- Read from a `SurfaceState` for a waiting surface, from the live grid for the active one — one function, given the
  pieces either holds.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| The first image of a surface: first cell holding a content, the fallbacks | — | Not unit-tested (in `MainForm`, see Iteration 5) |
| A preview's times and its frame at a tick: one per interval, capped, looping | `tests/ImageGridFusion.Tests/Composition/SurfacePreviewTests.cs` | Create |
| The tooltip's lines from a surface's summary | `tests/ImageGridFusion.Tests/Composition/SurfacePreviewTests.cs` | Create |

---

## Open Questions

- [x] ~~Which menu holds the interval?~~ → The surface strip's context menu (right click), remembered between sessions
- [x] ~~The default interval?~~ → 0.25 s
- [x] ~~The first image: with its cell's look or raw?~~ → With its look, the Background aside
- [x] ~~A first cell empty?~~ → The first cell holding a content
- [x] ~~A surface without a cell image?~~ → An empty box
- [x] ~~A text or a PDF first: still or animated?~~ → As in the grid: animated when its pages turn in its cell
- [x] ~~The tooltip's contents?~~ → The three lines proposed, plus the Borders and Seams among the effects, plus the
  first file names

---

## Design Iterations

### Iteration 1 — 2026-11-20

Scoping answered: the preview is the surface's **first image**, **animated** at an interval chosen in a menu (0.10 /
0.25 / 0.50 / 1.00 s, or not animated); the thumbnail is an **option thumbnail** (56 × 40, caption below); a **detailed
tooltip** is added; nothing else changes in the tab. Exploration (one direct pass, the subject declared simple): the
strip is built in `ShowSurfaceOptions`; a content's frame comes from `PageSource.PageAt` / `Render`.

### Iteration 2 — 2026-11-20

The interval is chosen by a right click on the surface strip, 0.25 s by default, remembered as an app setting; the
first image is drawn with its cell's look minus the Background, the first cell holding a content, else an empty box.

### Iteration 3 — 2026-11-20

A text or a PDF previews as in the grid. The tooltip gets a fourth line, the first file names, and its effects line
names the Borders and the Seams too. No open question left.

### Iteration 4 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree on `feature/surface-thumbnails`.

### Iteration 5 — 2026-11-20 — 🧭 Implementation choices

No project rule broken. Choices the frozen design did not state:

- **Pieces**: `Composition/SurfacePreview` (times, frame at a tick, tooltip — pure), `UI/SurfaceStrip`
  (`ThumbnailStrip<int>`), `UI/SurfacePreviews` (the cache and its worker), `UI/MainForm.SurfacePreviews.cs` (keys,
  painting, timer, menu); `GridPreview.SourceName` made internal for the tooltip's names.
- **The cell's shape**: the surface's layout on a canvas 1000 px wide at the format's ratio, shrunk by its Borders' gap
  when on (`Compositor.Cells`); its first cell fitted whole in the box, centered, the grey box showing around it.
- **Drawn small**: `Compositor.DrawCell` straight into a bitmap of the box's size, not `CellCopy.Render` at native size
  then reduced — the same effects, without a large render per frame.
- **The timing of a waiting surface's content** (trim, speed, starting point) is read from the image's state as it
  stands, not from the waiting surface's look: an image shared by two surfaces with different Frames settings previews
  with the other's timing. Its look (crop, colors…) is the surface's own.
- **At most 600 frames** a preview (`SurfacePreview.MaxFrames`): past it, the preview loops on the beginning of the
  content (60 s at 0.10 s). Until its frames are drawn, a playing content shows its current bitmap.
- **Not animated still refreshes** the strip twice a second, so the active surface's thumbnail follows the grid's
  changes; the clock stops while the tab is hidden or the window minimized, every preview released then.
- **The tooltip** gains a last line, what a click and a right click do (replacing the old `MainSurfaceButtonTip`,
  removed); it is set when the pointer enters a thumbnail, so it does not change while it stays there.
- **The menu**: one item, *Preview animation* (🎞️), its submenu the five values, checked as in force — values without
  icons (RULES.md § Icons). A save failure says so on the status line (`MainStatusNotSavedSurfacePreview`).
- **Test Impact row 1** (the first image and its fallbacks) is not unit-tested: it reads the live grid and the waiting
  surfaces in `MainForm`; rows 2 and 3 are (`SurfacePreviewTests`, 12 tests).
- **SHORTCUTS.md untouched**: it lists no context menu, and the right click opens one.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 5 | 2026-11-20 | Strip, previews cache, menu, setting, texts (en + fr) |
| Unit tests | 5 | 2026-11-20 | `SurfacePreviewTests`, 12 tests, passing |
| README | 5 | 2026-11-20 | README, GLOSSARY, RULES — both languages where they exist |
| SHORTCUTS | 5 | 2026-11-20 | Not applicable: no key nor mouse shortcut, a context menu only |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Does the first image's preview move? | Animated every 0.10 / 0.25 / 0.50 / 1.00 s, chosen in a menu; the menu also offers not animating | 2026-11-20 |
| 2 | The thumbnail's shape? | An option thumbnail (56 × 40, caption below) | 2026-11-20 |
| 3 | Beyond the preview, what is too plain? | A detailed tooltip | 2026-11-20 |
| 4 | Simple or tricky? | Simple — one scout pass | 2026-11-20 |
| 5 | Which menu holds the interval? | A right click on the thumbnails, remembered | 2026-11-20 |
| 6 | The default interval? | 0.25 s | 2026-11-20 |
| 7 | The first image with its cell's effects? | With its effects | 2026-11-20 |
| 8 | An empty first cell, or no image at all? | The first image found, else an empty box | 2026-11-20 |
| 9 | A text or a PDF first: animated or still? | As in the grid | 2026-11-20 |
| 10 | The tooltip's contents? | The three lines proposed, plus the file names, plus the active global effects | 2026-11-20 |

---

*Last updated: 2026-11-20*
