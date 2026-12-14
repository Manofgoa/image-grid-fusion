# Auto Output Format

> Working document — computing the best output format for the grid, the cells' separators with it, so
> that the images show as much of their content as possible without zooming any of them out.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

Today two features each solve half of the problem:

| Existing | What it does | Where |
|---|---|---|
| **Free format** | Among the ratios between 9:16 and 21:9, the one where the fitting rule loses the least of the images — cropped part plus bands, each cell weighted by its area. Recomputed continuously; the separators never move | `OutputFormats.FreeRatio` (`Composition/OutputFormat.cs`), read by `GridPreview.FreeRatio` |
| **↔ Auto / ↕ Auto** (layout strip) | One-shot: the vertical or horizontal separators moved so every cell is shaped like its image — side by side the images get the same height, stacked the same width — then every image shown whole, centered. The canvas's ratio never changes | `LayoutAutoSize.Fitted`, called by `GridPreview.AutoSizeCells` |

The request (user, 2026-12-07): *"Calcul du meilleur format possible (auto). Un peu comme les auto de tailles
de cellules. D'ailleurs les 2 vont ensemble, quand on fait auto de format ça fait auto vertical/horizontal des
cellules le cas échéant. Le but dans tous les cas est de trouver le format qui permet d'afficher le plus du
contenu sans dézoomer les autres."*

**Goal**: one computation finding, **together**, the canvas ratio and the separators' positions that show the
most of the images' content, every image keeping its zoom.

No row of `workfiles/TODO-FEATURES.md` matches this request.

---

## Agreed Design (scoping, 2026-12-07)

### Two Forms

The Auto exists in **both** forms:

| Form | Behaviour |
|---|---|
| **One-shot action** | Like ↔ / ↕ Auto: computes once, applies the ratio found and the separators found, one step of the undo history. The format stays editable afterwards |
| **Auto format** | A thumbnail of the Format tab, beside the others — the Free format kept as it is: while it is the format in force, its **ratio alone** follows the content, as the Free format's does, judged with the separators **where they stand**. The separators move with the one-shot action only, so a separator the user drags is never undone |

### Format and Separators Optimised Together

In the one-shot action, the ratio and the separators are searched **jointly**, not one after the other: a ratio is only judged with
the separators at their best for it. Both orientations move — the vertical separators and the horizontal ones,
those the layout has; a layout with neither (one cell) only gets its ratio.

### The Criterion — Zooms Kept, Least Cropped

- **Every image keeps its zoom** (`ImageLook.Zoom`, its fit mode, its focus): the Auto never zooms an image out
  to show more of it. *"Sans dézoomer les autres"*.
- Among the candidate ratio + separators, the one where the images **show the most of their content** wins: the
  share of each image's pixels (`ImageLook.Shown`, its crop applied) drawn inside its cell at its zoom.
- Ties — every image shown whole, e.g. images still at their arrival zoom (Contain) — are broken by the **fewest
  bands** (the cell area the image leaves empty).
- An image still on its **arrival zoom** (`ImageLook.ZoomOnArrival`) is computed again for its new cell, as a
  separator change already does (RULES.md § Arrival Zoom): it is judged at the zoom Contain gives in the candidate
  cell — shown whole — so its only cost is its bands.
- Texts and empty cells are left out, as in the Free format and `LayoutAutoSize` (a text takes its cell's shape).

---

## Algorithm

- **Bounds**: the Free format's, 9:16 to 21:9 (`OutputFormats.MinFreeRatio` / `MaxFreeRatio`).
- **Search**: the ratio is searched on a log scale between the bounds (`LayoutAutoSize.Best`: samples, then a
  golden-section refinement); **each candidate ratio is judged with its own best separators** — both orientations,
  fitted by `LayoutAutoSize.Fitted` against the criterion, up to three rounds — and the best pair is kept
  (`AutoFormat.Fitted`). The Auto format runs the ratio search alone, the layout as it stands (`AutoFormat.Ratio`).
- **One pure class**, `Composition/AutoFormat`: inputs the layout, the
  images as shown with their looks, the borders' gap (`Compositor.Cells`); output the ratio and the layout. Used
  by both forms.
- **Cost per cell** in a canvas 1 wide, `1 / ratio` high: the image drawn by `FitCalculator.Scale` × its zoom
  (`ImageLook.ZoomIn` against the candidate cell; for Auto-fit, an image on its arrival zoom judged at Contain's, since
  the button shows it whole again), as if centered: the share of the image drawn outside the cell (lost content) times
  the cell's area, plus the cell's area left uncovered (bands) times 0.01 — so bands only break the ties; the focus and
  the fine angle are not read. The Auto format judges an arrival zoom as it stands: a format change never brings it
  back (RULES.md § Arrival Zoom).
- **Surfaces**: the computation reads the **active surface** only; the other surfaces take the ratio found, as they
  share the format.
- **Result of the one-shot action** (`MainForm.FitFormat`): the separators found applied (`GridPreview.FitFormat`),
  then the **Custom format** holding the ratio found, through the Custom fields' route (`MainForm.ApplyCustom`);
  **Exact pixels kept as it was** — on, its longer side kept and the other one following the ratio, within
  `CustomFormat`'s bounds; off, the ratio's smallest whole numbers within 0.2 % (`AutoFormat.Simplest`: `25:12`) —
  then the images still on their arrival zoom shown whole again (`GridPreview.RefitArrivalZooms`); one step of the
  undo history.

---

## UI

- **One-shot action**: **🪄 Auto-fit** / **🪄 Ajuster**, a button of the **Format tab's options**, after the Custom
  format's fields and Exact pixels (`MainForm._formatAutoFit`, `UiIcons.FormatAutoFit`), its tooltip saying what it does.
- **Auto format**: `OutputFormat.Auto`, right after Free, its thumbnail in `FormatStrip` drawn at the ratio found —
  plain, Free alone keeping the dashed outline —, its name `Auto` in both languages, its tooltip giving the ratio.
- `GLOSSARY.md` / `GLOSSARY.fr.md`, `README.md` / `README.fr.md` (Format section), `RULES.md` § Output Format. No
  shortcut, so `SHORTCUTS.md` is unchanged.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| A single image at zoom 1: the ratio found is its own (nothing cropped, no band) | `tests/ImageGridFusion.Tests/Composition/AutoFormatTests.cs` | Create |
| Two images side by side, landscape and portrait: the separator gives each cell its image's shape and the ratio makes their heights equal — nothing cropped | same | Create |
| Stacked images: the same with the horizontal separator and equal widths | same | Create |
| An image zoomed in (zoom > 1) is never judged at a lower zoom: the result keeps its zoom | same | Create |
| Ties (every image whole) broken by the fewest bands | same | Create |
| Texts and empty cells left out; nothing to weigh → the format's fallback | same | Create |
| The ratio stays within the bounds chosen | same | Create |
| The ratio found goes into the Custom fields as small whole numbers | same | Create |
| Four cells are fitted fast enough for a button | same | Create |

---

## Open Questions

- [x] ~~Ratio bounds: the Free format's 9:16 to 21:9, or the Custom format's 1:10 to 10:1?~~ → 9:16 to 21:9, the Free
  format's
- [x] ~~Auto format and separators: does the continuous form move the separators too — at every change, which would
  undo a separator the user drags — or only its ratio, the separators moving with the one-shot action only?~~ → Its
  ratio only; the separators move with the one-shot action only
- [x] ~~Free and Auto side by side: keep the Free format as it is, or replace it by the Auto format?~~ → Both kept:
  Free unchanged, Auto added beside it
- [x] ~~Where is the one-shot action: in the Format tab's options, in the layout strip beside ↔ / ↕ Auto, or both?~~ →
  The Format tab's options
- [x] ~~What the one-shot action leaves as the format: the Custom format holding the ratio found (Exact pixels kept as
  they were — on, its longer side kept and the other one following), or something else?~~ → The Custom format at the
  ratio found, Exact pixels kept as they were
- [x] ~~Surfaces (the format is shared by every surface): the Auto computed on the active surface only, or on all of
  them?~~ → The active surface only
- [x] ~~Weighting: each cell's loss weighted by its area (as Free), or each image counting the same whatever its cell's
  size?~~ → By the cell's area, as Free

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-12-07

Initial design from the request and the scoping batch: both a one-shot action and an Auto format; the ratio and the
separators of both orientations optimised together; criterion — every zoom kept, the most of the images' content
shown, ties broken by the fewest bands. Seven questions left open.

### Iteration 2 — 2026-12-07

Four questions answered: the Auto format follows the content with its **ratio alone**, the separators moving with the
one-shot action only; the **Free format is kept** beside it; the bounds are Free's, **9:16 to 21:9**; the one-shot
action is a button of the **Format tab's options**.

### Iteration 3 — 2026-12-10

The last three questions answered: the one-shot action leaves the **Custom format at the ratio found**, Exact pixels
kept as it was; the Auto reads the **active surface** only; each cell's loss is **weighted by its area**, as Free.
No question left open.

### Iteration 4 — 2026-12-14 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree on `feature/auto-output-format`.

### Iteration 5 — 2026-12-14 — 🧭 Implementation choices

No rule broken. Choices the design left open:

- **The search is nested**, each ratio judged with its own best separators: searched one after the other, the ratio
  then the separators, the first draft stayed on a saddle (two square cells for a 4:3 and a 3:4 image) — caught by
  the tests.
- **A weighted sum, not a strict order**: the bands cost 0.01 of a lost share, so they break the ties of the content
  shown and never outweigh it.
- **The cost reads the image as if centered**: neither the focus nor the fine angle's cover scale — a candidate is
  judged on what its shape can show.
- **Arrival zooms**: the Auto format judges them as they stand (a format change never brings one back); Auto-fit
  judges them shown whole, then shows them whole again (`GridPreview.RefitArrivalZooms`).
- **Exact pixels off**: the Custom fields take the ratio's smallest whole numbers within 0.2 % (`AutoFormat.Simplest`).
- **The button**: 🪄 *Auto-fit* / *Ajuster*, after Exact pixels; the **Auto thumbnail** right after Free, plain.
- **Two more tests** than planned: `Simplest`, and the time of a four-cell fit (under 1.5 s).

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 4, 5 | 2026-12-14 | `AutoFormat`, `LayoutAutoSize` opened to a cost, `OutputFormat.Auto`, `FormatStrip`, `GridPreview.AutoRatio` / `FitFormat`, `MainForm.FitFormat`, texts EN + FR |
| Unit tests | 4, 5 | 2026-12-14 | `AutoFormatTests`, 9 tests, green |
| README | 4 | 2026-12-14 | README, GLOSSARY, RULES, EN and FR |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Form of the Auto: one-shot button, a new Auto format, or the Free format improved? | Both: one-shot **and** an Auto format | 2026-12-07 |
| 2 | How does it act on the separators: optimised together, ↔/↕ Auto after, or format alone? | Optimised together | 2026-12-07 |
| 3 | "Sans dézoomer les autres": zooms kept and least cropped, images whole and fewest bands, or no image below its native size? | Zooms kept, least cropped | 2026-12-07 |
| 4 | Depth of the exploration | Straightforward — one scout pass | 2026-12-07 |
| 5 | Ratio bounds | 9:16 to 21:9, the Free format's | 2026-12-07 |
| 6 | Does the continuous Auto format move the separators too? | Its ratio only; the separators move with the one-shot action | 2026-12-07 |
| 7 | Free and Auto side by side | Both kept | 2026-12-07 |
| 8 | Place of the one-shot action | The Format tab's options | 2026-12-07 |
| 9 | What the one-shot action leaves as the format | The Custom format at the ratio found, Exact pixels kept | 2026-12-10 |
| 10 | Surfaces: active one or all | The active surface | 2026-12-10 |
| 11 | Weighting of the cells | By their area, as Free | 2026-12-10 |

---

*Last updated: 2026-12-14*
