# Helper Indicators on Change

> Working document — every green helper indicator showing a value shows as soon as that value changes,
> whatever changed it: a separator dragged, the layout strip's Auto, an arrival reshaping the other cells…
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

User request (2026-11-20): *« Tout affichage vert doit se faire dès qu'il est modifié. Par exemple le
zoom/décalage doit s'afficher. Par ex si je redimensionne une cellule, ou si j'applique les
dimensionnements auto de layout. »*

Today only the **position readout** follows the rule « shown whenever its value changes, whatever changed
it » (RULES.md § Position Readout): `GridPreview.UpdateReadouts`, called at each paint, compares every
image's export offset with the one last painted. The other value indicators are shown **route by route**:

| Indicator | Shown today by | Misses |
|---|---|---|
| Zoom badge | `ShowZoomBadge` called by the wheel (`ZoomAt`), the Zoom slider, `FitSelected`, `ShowRestored` | A separator reshaping a cell in a fit mode, the layout strip's **Auto** (`AutoSizeCells` → `ShowWhole`), an arrival or a deletion recomputing the arrival zoom of the other cells, the format, any new route. And **one image at a time** (`_zoomBadgeImage`) |
| Blur bars, crop kept-part edges (outside their handles) | `ShowRestored` only, for the **first** image changed | Every route but an undo / redo |
| Position readout | `UpdateReadouts`, at each paint | — (already the rule) |

Scope agreed (Q&A 1–3): the **value indicators and the bars** — the zoom badge, the position readout, the
blur bars and the crop's kept-part edges; **every cell** whose value changed; one mechanism, **a comparison
at paint**, so a new route is covered by itself. The guides of the stops (§ Guides Approach) stay as they
are: shown while an image is moved, and by a restore.

---

## Behaviour

### The Rule

A value indicator shows over a cell **whenever the value it shows changes while the image stays in its
cell**, whatever changed it — the image's look, a separator, the layout strip (its Auto included), the
format, the Borders' gap, another image arriving or leaving, an undo / redo.

| Indicator | Value compared | Shows |
|---|---|---|
| Zoom badge | The percentage drawn (`ZoomOf`, rounded as painted) **and the cell's size in the export** — a free zoom keeps its percentage on a reshaped cell while the image visibly grows or shrinks, so a reshaped cell shows its badge too | The badge over the cell |
| Position readout | The export offset (`ExportOffsets`) — unchanged | The cross, the line, the `x / y` text |
| Blur bars | The sharp rectangle in the export's cell pixels | The bars without grips, as the restore flash draws them |
| Crop kept-part edges | The kept part as drawn in the export's cell pixels | The edges without grips, as the restore flash draws them |

- **Every cell** whose value changed shows its own indicator, each on its own clock: the zoom badge becomes
  per image, like the readouts (`_readouts`), never a single `_zoomBadgeImage`.
- **Same timing as today**: held 1 s at full opacity, faded over 0.3 s; **held while `InGesture`** — a
  separator dragged keeps them at full opacity, the hold starting on release (as the readouts).
- **Not shown**, as for the readout: an image new in its cell (arrived, replaced, shifted, swapped), a cell
  showing the crop edit view, the Animations motion playing (time 0 read), the window or the explorer's
  splitter resized — the values are read in **export pixels**, which these do not change.
- **Bars already shown as handles** (their tab selected, the effect on, the selected cell) are not drawn a
  second time: the handles show them.
- A bar indicator shows only while its effect is **on**.
- **An arrival or a deletion** reshaping the other cells shows their indicators too — their arrival zoom
  computed again (§ Arrival Zoom), their cells' size changed: no exception for a grid starting over; only the
  image new in its cell shows nothing.
- **Cells only**: the layers keep their behaviour of today (their zoom badge and readout untouched). The
  guides of the stops stay shown while an image is moved and by a restore, unchanged.

### One Mechanism

`UpdateReadouts` grows into one comparison of **every indicator value** per image (working name
`UpdateIndicators`), at each paint, against the values last painted — the same starting-value rule: an
image new in its cell takes its values as the new start and shows nothing.

- The values per image are one record (working name `IndicatorValues`: zoom percent, export cell size,
  offset, blur area, crop area), computed from the **export's cells** (`CanvasSizer.Compute`, `Compositor.Cells`) and compared
  field by field — a pure function, testable (§ Test Impact).
- The explicit `ShowZoomBadge` calls of the slider and the fit modes go: the comparison covers them. The
  wheel's (`ZoomAt`) stays, for a bound reached — the value unchanged — and the Alt + wheel of the crop edit
  view, where the comparison shows nothing.
- The crop edges compare the kept part **as drawn**: moving, zooming or turning a cropped image shows them
  too, not only a change of the crop's sides.
- The zoom badge is held at full opacity while `InGesture`, like the readouts: a wheel burst holds it until
  the burst ends, then 1 s.
- `ShowRestored` keeps the **guides** only; its zoom badge and its bars come from the comparison, now for
  every image changed, no longer the first one only.

### Rules Updated

- RULES.md § On-Cell Helper Indicators gains a paragraph *« Shown on Change »* stating the rule above, the
  position readout's section pointing to it; § Undo History's restore paragraph says the guides alone are
  shown by `ShowRestored`, the rest by the rule.
- GLOSSARY.md (+ `.fr.md`): the zoom badge, if it has no row, is not added — only *Position readout* and
  *Helper indicator* rows are touched, if their wording says otherwise.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| Two `IndicatorValues` differing by the zoom percent, the offset, the blur area or the crop area name exactly that indicator as changed | `tests/ImageGridFusion.Tests/Composition/IndicatorValuesTests.cs` | Create |
| A reshaped cell changes the zoom badge's values — the percent with a fit mode, the cell size with a free zoom | same | Create |
| The blur area follows the cell's export size (a separator moved changes it) | same | Create |
| Values unchanged in export pixels when only the preview's size changes (window resize shows nothing) | same | Create |

The painting and the timers stay in `GridPreview` (WinForms, no test project for it): checked by hand.

---

## Open Questions

- [x] ~~**Free zoom on a reshaped cell**: shown only when the number changes, or every reshaped cell?~~ →
      Every reshaped cell shows its badge: the export cell size joins the badge's compared values
- [x] ~~**Layers**: do layers follow the rule too?~~ → Cells only; the layers keep their behaviour
- [x] ~~**A deletion or an arrival** reshaping the other cells: their badges shown?~~ → Yes, no exception;
      only the image new in its cell shows nothing
- [x] ~~**The undo flash's guides** stay restore-only?~~ → Yes, unchanged

---

## Design Iterations

### Iteration 1 — 2026-11-20

Initial design from the request and the scoping batch: one comparison at paint of every value indicator per
image (zoom badge, position readout, blur bars, crop edges), in export pixels, for every cell, the readout's
timing and starting-value rule; the zoom badge made per image; explicit `ShowZoomBadge` calls removed but
the bound reached; `ShowRestored` keeping the guides. Four open questions front-loaded.

### Iteration 2 — 2026-11-20

The four open questions answered (Q&A 5–8): a reshaped cell shows its zoom badge even with a free zoom
(the export cell size compared with the percentage); cells only, the layers untouched; an arrival or a
deletion shows the other cells' indicators like any change; the guides unchanged. No open question left.

### Iteration 3 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree on `feature/helper-indicators-on-change`.

### Iteration 4 — 2026-11-20 — 🧭 Implementation choices

No rule broken. Choices the frozen design left open:

- **The wheel keeps its explicit badge** (`ZoomAt` → `ShowZoomBadge`): besides the bound reached, it is the only
  way the Alt + wheel of the crop edit view shows its badge, the comparison skipping that cell.
- **The crop edges compare the kept part as drawn**, as the design's table says: a move, a zoom or a turn of a
  cropped image shows them, where the old restore flash showed them only for a change of the crop's sides and
  never after a turn.
- **The zoom badge is held while `InGesture`**, sharing the readouts' timer and hold: a wheel burst keeps it at
  full opacity until the burst ends (`_wheelEnd`), then 1 s — before, 1 s after the last notch.
- **One store, one timer** for the four indicators (`_indicators`, keyed by image and `HelperIndicator`;
  `_indicatorTimer`); the badge's own timer and its single image are gone, a badge repaint invalidating its
  whole cell.
- **The undo flash keeps only the guides**, for the first image moved, as before for the guides.
- **README**: the Auto buttons named among what shifts the position readout too.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 4 | 2026-11-20 | `Composition/IndicatorValues`, `GridPreview.UpdateIndicators` and the per-image indicators |
| Unit tests | 4 | 2026-11-20 | `IndicatorValuesTests`, 7 tests |
| README | 4 | 2026-11-20 | Zoom percentage, position, undo paragraphs, EN + FR |
| RULES.md / GLOSSARY | 4 | 2026-11-20 | RULES § Shown on Change, § Undo History, § Position Readout; Helper indicator and Position readout rows, EN + FR |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Which green indicators show as soon as their value changes? | The values and the bars: zoom badge, position readout, blur bars, crop edges — not the guides | 2026-11-20 |
| 2 | On which cells, when a separator or Auto changes several? | Every cell whose value changed | 2026-11-20 |
| 3 | How to guarantee it for future routes? | A comparison at paint, like the position readout | 2026-11-20 |
| 4 | Is the subject simple or tricky / long? | Simple — one scout pass | 2026-11-20 |
| 5 | Free zoom on a reshaped cell: badge only when the number changes, or every reshaped cell? | Every reshaped cell | 2026-11-20 |
| 6 | Layers follow the rule too? | Cells only | 2026-11-20 |
| 7 | Arrival / deletion recomputing the other cells' zoom: badges shown? | Yes, like the rest | 2026-11-20 |
| 8 | Undo flash's guides stay restore-only? | Yes, unchanged | 2026-11-20 |

---

*Last updated: 2026-11-20*
