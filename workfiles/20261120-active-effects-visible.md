# Active Effects Visible

> Working document — seeing which effects are on in a cell, a layer or the background image without selecting it.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

Today the effect tabs' activation checkboxes say which effects are on **for the selected cell only**
(RULES.md § Effects Toolbar): to know what another cell carries, the user has to select it and read the
tabs. This workfile adds an **effects strip** — a row of the effect icons — drawn over the **hovered**
target, as the × and the ✥ handle already are.

Scope agreed at scoping (Q&A 1–4):

- **Shape B**: a strip of icons, at the **top-left corner**, shown **on hover** — nothing drawn at rest.
- **What counts**: the effects that **differ from their target's default state**, never a mere checkbox.
- **Targets**: the cells, the layers and the Grid background's image.
- **Depth**: straightforward — a single exploration pass.

Components: `UI/GridPreview.cs` (hover, painting, tooltip), `UI/GridPreview.Layers.cs` (layer hit-test),
`Composition/LookPreset.cs` (`Saved` already decides "differs from default" for a cell),
`Composition/GridLayers.cs` (`Layer.DefaultLook`), `Composition/BackgroundImage.cs` (`DefaultLookFor`),
`UI/UiIcons.cs` and `UI/EffectIcons.cs` (the tabs' icons, mapped in `MainForm.UpdateEffectIcons`).

---

## Which Effects Show

An effect shows when it **differs from the default state of its target**, so a strip is empty — and not
drawn — on a target nobody touched:

| Target | Default look | Notes |
|---|---|---|
| Cell | `ImageLook.None` — Background on, automatic | The rule of `LookPreset.Saved`: the Background when it differs from its default, **off included**, read through `UnforcedBackground()` so the Grid background's forcing never shows; the Zoom only once changed since arrival, or the image moved meanwhile (§ Arrival Zoom: the arrival zoom is not a choice); every other effect when on |
| Layer | `Layer.DefaultLook` — Background off | The Background shows when **on** — off with changed settings: see Open Questions; the rest as a cell |
| Background image | `BackgroundImage.DefaultLookFor(image)` — Background off, Fill pressed, a video's Volume on at 0 % | Fill pressed and a muted sound do not show; Contain, a free zoom, a heard volume do |

- **One definition** for the three targets, comparing a look with its target's default look effect by
  effect (name to be chosen, e.g. `ActiveEffects.Of(look, defaultLook)`), in the toolbar's order; the
  cell's case gives exactly `LookPreset.Saved`. A new effect is covered by it.
- An effect that **does not apply** to the content (Frames on a still) is never on, so never shown.

---

## The Strip

- **Where**: the hovered target's **top-left corner**, inset like the × (`ButtonInset`) — the one corner
  nothing else uses: the ×, the zoom badge and the position readout hold the top-right, the ✥ the center,
  the *Cutting out…* / *Not upscaled* badges the bottom center, the file name the bottom-left, the
  progress line the bottom edge.
- **What**: one icon per effect shown, **the icon of its tab** — the same `UiIcons` field, Crop's
  `EffectIcons.Crop` drawing (RULES.md § Icons: one icon per action) — at 16 logical px, in the
  toolbar's order.
- **Look — not a helper indicator**: it is interaction feedback, like the × (RULES.md § On-Cell Helper
  Indicators), so **never fluorescent green**: the icons in their own colors on a dark translucent pill,
  the *Cutting out…* badge's black (alpha 190), square corners. The emojis keep their colors (Direct2D,
  `UiIcon`), never redrawn in one color.
- **When**: with the × — over the hovered cell, while nothing is dragged, the grid not locked by an export;
  never in `Compositor`, never exported, never copied (Cell copy) nor read by the eyedropper (it reads
  a snapshot of `Compositor.Draw`).
- **Nothing**: a cell with no effect shown, an empty cell, a text laying out its zoom with nothing else.

---

## Layers and the Background Image

- **Layers**: while the Layers tab is selected — the layers taking the mouse (`LayersActive`) — the strip
  shows over the **hovered layer**, at the top-left of its box (placement for a turned layer: see Open
  Questions). With the Layers tab not selected, the cell under the cursor shows its own, the layers being
  out of the mouse's way.
- **Background image**: see Open Questions — it has no hover of its own outside its edit view.
- **Edit views** (layer, background): the edited target is the view's one cell, so its strip shows by
  hovering it, as any cell's — its default look being its target's (layer or background), never a cell's.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| A cell's effects shown are exactly `LookPreset.Saved`: an untouched cell shows none; the Background off shows; the Background forced off by the Grid background does not; the arrival zoom does not, a wheel zoom does | `tests/ImageGridFusion.Tests/Composition/ActiveEffectsTests.cs` | Create |
| A layer's default look shows nothing; its Background turned on shows | same | Create |
| A background image's default look (Fill, a muted video) shows nothing; Contain, or its Volume raised, shows | same | Create |
| The effects come in the toolbar's order (`ImageEffect` order) | same | Create |

The strip's drawing and hover are UI, checked by hand.

---

## Open Questions

- [ ] **Selected cell**: does the selected cell keep its strip when not hovered (its tabs already say it), or only the hovered target?
- [ ] **Click on an icon**: selects the target and that effect's tab, or the strip is a readout only (clicks go through to the cell)?
- [ ] **Icon tooltip**: each icon's tooltip gives its effect's name and key values (the `LookPreset.Describe` line, `Crop — 16:9`), or the effect's name only, or none?
- [ ] **Narrow cell, many effects**: wrap onto a second row, or cut with a `+N` chip at the end?
- [ ] **Turned layer**: the strip at the top-left of the upright rectangle around the layer's box, kept inside the canvas, or turned with the box?
- [ ] **Background image outside its edit view**: show its strip somewhere (top-left of the canvas while the Grid background tab is selected and no cell is hovered), or only in its edit view?
- [ ] **A layer's Background**: with a layer's default Background off, does a Background turned off but with changed settings count (the cell's rule compares the whole state), or only a Background on?
- [ ] **Show every strip at once**: a key held (e.g. Tab, Alt being taken by Alt + wheel) showing every target's strip together, or hover only for now?

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-20

Initial design from the scoping batch: shape B (an icon strip at the top-left corner, on hover), the
effects differing from their target's default (one definition, the cell's case being `LookPreset.Saved`),
cells, layers and the background image as targets. Four mockups were drawn first (A strip always,
B strip on hover, C count pill, D tooltip only). Exploration: the top-left corner is the only free one;
`LookPreset.Saved` already decides the cell's case; `Layer.DefaultLook` and
`BackgroundImage.DefaultLookFor` give the other targets' defaults.

---

## Implementation Log

Which delivery steps are done, and in which iteration. A step that does not apply
says so rather than staying blank.

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| README | | | |

---

## Q&A Log

Questions asked by the agent during design, with user responses.

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Which shape among the mockups A (strip always), B (strip on hover), C (count pill), D (tooltip only)? | B — strip on hover | 2026-11-20 |
| 2 | Which effects count as on? | Those differing from their default state (the Background only when it differs, not the arrival zoom) | 2026-11-20 |
| 3 | Which targets carry it? | Cells, layers and the background image | 2026-11-20 |
| 4 | Straightforward or tricky? | Straightforward | 2026-11-20 |

---

*Last updated: 2026-11-20*
