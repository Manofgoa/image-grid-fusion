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

An effect shows when it is **on**, or off while it **differs from the default state of its target** (Iteration
8 — the table below gives the defaults the off effects are read against):

| Target | Default look | Notes |
|---|---|---|
| Cell | `ImageLook.None` — Background on, automatic | Every effect on, its Background and an arrival zoom included; struck: the Background turned off by the user (its default being on), never by the Grid background unless it keeps settings of its own, and any effect off keeping settings that differ from the defaults |
| Layer | `Layer.DefaultLook` — Background off | Every effect on; struck: an effect off keeping settings that differ from the defaults — a Background off with changed settings among them |
| Background image | `BackgroundImage.DefaultLookFor(image)` — Background off, Fill pressed, a video's Volume on at 0 % | Every effect on — its Fill zoom and muted Volume included; struck: its Zoom or Volume turned off (on by default), or an effect off keeping settings that differ |

- **One definition** for the three targets, `Composition/ActiveEffects.Of(look, defaults)`, in the toolbar's
  order, each effect shown **on** or **off** (`ActiveEffect`):
  - **On**: the effect is on — its tab's checkbox checked —, at its default settings too: a cell's Background
    on by default, a background image's Fill and muted Volume, an arriving image's zoom (Iteration 8).
  - **Off — drawn struck through**: the effect is off and either its default is on (a cell's Background
    turned off by the user, a background image's Volume or Zoom turned off), or the settings it keeps differ
    from the default's (`TurnOn` read against the default's `TurnOn`) — so an effect turned off, by Ctrl +
    click or by its tab's checkbox, stays reachable to be turned on again. A cell's Background turned off by
    the Grid background shows only when its kept settings differ.
  - A new effect is covered by it.
- **Its tooltip line**: `ActiveEffects.Describe` → `LookPreset.Line(look, effect)`, the line `Describe`
  writes; an effect off reads the settings it keeps, marked off (`Blur — Gaussian, 40 % (off)`), or
  `Volume — off` when it keeps none (`Strings.UiDescOff`).
- An effect that **does not apply** to the content (Frames on a still) is never on, so never shown.

---

## The Strip

- **Where**: the hovered target's **top-left corner**, inset like the × (`ButtonInset`) — the one corner
  nothing else uses: the ×, the zoom badge and the position readout hold the top-right, the ✥ the center,
  the *Cutting out…* / *Not upscaled* badges the bottom center, the file name the bottom-left, the
  progress line the bottom edge.
- **What**: one icon per effect shown, **the icon of its tab** — `UiIcons.Effect(effect)`, which the tabs
  read too (`MainForm.UpdateEffectIcons`), Crop's drawing a field of its own, `UiIcons.Crop` (RULES.md § Icons:
  one icon per action) — at 16 logical px, in the toolbar's order. Drawn by `GridPreview.EffectsStrip.cs`.
- **Look — not a helper indicator**: it is interaction feedback, like the × (RULES.md § On-Cell Helper
  Indicators), so **never fluorescent green**: the icons in their own colors on a dark translucent pill,
  the *Cutting out…* badge's black (alpha 190), square corners. The emojis keep their colors (Direct2D,
  `UiIcon`), never redrawn in one color.
- **When**: over the **hovered** target with the × — and over the **selected** target too, hovered or
  not (a selected cell, or the selected layer) — while nothing is dragged — an image, a layer pressed or
  turned —, the grid not locked by an export, the eyedropper not armed;
  never in `Compositor`, never exported, never copied (Cell copy) nor read by the eyedropper (it reads
  a snapshot of `Compositor.Draw`).
- **Nothing**: an empty cell, a target with no effect on and none struck (a layer at its default look).
- **Narrow target**: one row only; the icons that do not fit give way to a **`+N`** chip at its end, in the
  same pill, its tooltip listing the effects it stands for.

### Clicks and Tooltips

- **Hovering an icon** shows its tooltip: the effect's name and key values — its `LookPreset.Describe`
  line (`Crop — 16:9`), computed against the target's own default, in the UI language.
- **Clicking an icon** selects its target — the cell, the layer, or for the background image its edit view
  opened — and **selects that effect's tab** (`GridPreview.EffectStripClicked` → `MainForm.SelectEffect`), its
  options shown; the effect's on / off is untouched. **Ctrl + click** does the same and **toggles the
  effect** — the tab's checkbox route (`MainForm.ToggleEffect`), one undo step: an effect on is turned off,
  its settings kept, its icon then struck through; a struck one is turned back on with them. The `+N` chip
  only selects the target.
- **A struck icon**: the icon faded, a diagonal line across it from its bottom-left to its top-right corner,
  red over a dark halo — not a helper indicator's green. The strip takes
  the mouse on its own icons only (§ On-Cell Handles' priority rule), the rest of the cell keeping its
  gestures. A new shortcut row in `SHORTCUTS.md` / `SHORTCUTS.fr.md` (§ Mouse Over the Grid).

---

## Layers and the Background Image

- **Layers**: while the Layers tab is selected — the layers taking the mouse (`LayersActive`) — the strip
  shows over the **hovered layer** and the **selected** one, at the top-left of the **upright rectangle**
  around its turned box, never turned itself, kept inside the canvas. With the Layers tab not selected, the
  cell under the cursor shows its own, the layers being out of the mouse's way.
- **Background image**: while the **Grid background tab is selected** and it holds an image, its strip shows
  at the **canvas's top-left corner**, hovered or not — the cells covering it, it has no hover of its own.
  The strip of the top-left cell, when it shows too, goes just below it. A click on an icon opens the
  background's edit view, then selects that effect's tab, so the tab acts on the background
  (`GridPreview.BackgroundActive`, set by `MainForm` as `LayersActive`).
- **Show every strip at once** (a key held): not now — hover and selection only.
- **Edit views** (layer, background): the edited target is the view's one cell, so its strip shows by
  hovering it, as any cell's — its default look being its target's (layer or background), never a cell's.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| Every effect on shows on, at its defaults too: an untouched cell shows its Background, an arriving image its zoom; the Background off shows off; the Background forced off by the Grid background does not *(revised, Iteration 8)* | `tests/ImageGridFusion.Tests/Composition/ActiveEffectsTests.cs` | Create / Update |
| A layer's default look shows nothing; its Background turned on shows on; turned off with changed settings, it shows off *(revised, Iteration 7)* | same | Create / Update |
| An effect turned off with its settings kept away from the default shows off; turned off at its defaults, nothing; a cell's Background turned off by the user shows off, forced off by the Grid background nothing | same | Update |
| An effect off is described with its kept settings, marked off | same | Update |
| A background image's default look (Fill, a muted video) shows nothing; Contain, or its Volume raised, shows | same | Create |
| The effects come in the toolbar's order (`ImageEffect` order) | same | Create |
| The tooltip lines of a layer or the background image are described against their own default (a layer's Background on gets a line, its default off none) | same | Create |

The strip's drawing and hover are UI, checked by hand.

---

## Open Questions

- [x] ~~**Which effects count (Q&A 2)**: those differing from their default state, the Background only when it differs, not the arrival zoom~~ *(revised 2026-11-20, see Iteration 8: every effect on shows, at its defaults too)*
- [x] ~~**Selected cell**: does the selected cell keep its strip when not hovered (its tabs already say it), or only the hovered target?~~ → The selected target keeps its strip too
- [x] ~~**Click on an icon**: selects the target and that effect's tab, or the strip is a readout only (clicks go through to the cell)?~~ → Selects the target and that effect's tab
- [x] ~~**Icon tooltip**: each icon's tooltip gives its effect's name and key values (the `LookPreset.Describe` line, `Crop — 16:9`), or the effect's name only, or none?~~ → Name and key values
- [x] ~~**Narrow cell, many effects**: wrap onto a second row, or cut with a `+N` chip at the end?~~ → One row, cut with a `+N` chip
- [x] ~~**Turned layer**: the strip at the top-left of the upright rectangle around the layer's box, kept inside the canvas, or turned with the box?~~ → The upright rectangle, kept inside the canvas
- [x] ~~**Background image outside its edit view**: show its strip somewhere (top-left of the canvas while the Grid background tab is selected and no cell is hovered), or only in its edit view?~~ → At the canvas's top-left while the Grid background tab is selected
- [x] ~~**A layer's Background**: with a layer's default Background off, does a Background turned off but with changed settings count (the cell's rule compares the whole state), or only a Background on?~~ → Only a Background on (the background image's too) *(revised 2026-11-20, see Iteration 7: shown struck through)*
- [x] ~~**Show every strip at once**: a key held (e.g. Tab, Alt being taken by Alt + wheel) showing every target's strip together, or hover only for now?~~ → Hover and selection only for now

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

### Iteration 2 — 2026-11-20

Q&A 5–8: the selected target keeps its strip; a click on an icon selects the target and that effect's tab;
each icon's tooltip gives its `Describe` line; a narrow target cuts the row with a `+N` chip. Added
§ Clicks and Tooltips, and a test row for the tooltip lines against a non-cell default.

### Iteration 3 — 2026-11-20

Q&A 9–12: a turned layer's strip sits on its upright rectangle, inside the canvas; the background image's
strip shows at the canvas's top-left while the Grid background tab is selected, the top-left cell's going
below it; a Background whose default is off (a layer's, the background image's) shows only when on; no key
showing every strip at once. Added § Documentation. No open question left.

### Iteration 4 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree (`.claude/worktrees/active-effects-visible`, branch
`feature/active-effects-visible`). Scope frozen as the sections above stand.

### Iteration 5 — 2026-11-20 — 🧭 Implementation choices

- **The background strip's click opens its edit view**, then selects the tab: selecting the tab alone would
  have made it act on the selected cell, not on the background.
- **Hidden also** while the eyedropper is armed and while a layer is pressed or turned, besides a drag and an
  export's lock.
- **Over an icon, nothing under it is hovered**: `OnMouseMove` returns once the strip takes the cursor, so the
  cell's own hover (separators, bars, ✥) is left as it stood.
- **The cells' strips show while the Layers tab is selected too**, as the × does; the layers' strips are drawn
  over them.
- **One icon per effect** became `UiIcons.Effect`, the tabs reading it too, Crop's drawing the field `UiIcons.Crop`.
- **French term** *bandeau d'effets*: *barre des effets* already names the effects toolbar.
- **Not checked visually by the agent**: the strip shows on hover, which the agent cannot drive on the desktop;
  the instance launched for the user is the check.
- No project rule broken.

### Iteration 6 — 2026-11-20 — ⚙️ Post-implementation — Ctrl + click turns the effect off

User request: a Ctrl + click on an icon of the strip unchecks its effect. The target and the tab are selected
as by a plain click, then the effect is turned off through the tab checkbox's route, its settings kept; an
effect shown while already off is left off. § Clicks and Tooltips updated; `SHORTCUTS.md` / `.fr.md`,
`RULES.md`, the READMEs and the glossaries follow. No unit test: the change is a UI route.

### Iteration 7 — 2026-11-20 — ⚙️ Post-implementation — Effects turned off stay, struck through

User request: Ctrl + click made the effect vanish from the strip, with no way to turn it back on there. An effect
turned off — by Ctrl + click or by its tab's checkbox — whose kept settings differ from its default stays in the
strip, its icon struck through; Ctrl + click on it turns it back on. Ctrl + click now toggles. `ActiveEffects.Of`
returns each effect with its on / off; Q&A 11's answer is revised for every target. Tests, RULES, glossaries,
READMEs and shortcuts follow.

### Iteration 8 — 2026-11-20 — ⚙️ Post-implementation — Effects on by default show too

User request, during Iteration 7: the effects on by default — the Background, for one — must show. The strip now
shows **every effect on**, whatever its settings, as the tab's checkbox says — the arrival zoom included, being
on —, and keeps Iteration 7's struck icons for the effects off away from their default. The cell's case no longer
reads `LookPreset.Saved`. Q&A 2's answer revised.

---

## Documentation

| File | Change |
|---|---|
| `RULES.md` | A section *Active Effects Strip* under § Effects: the one definition against the target's default, preview only, not a helper indicator, the top-left corner, a new effect covered by itself |
| `GLOSSARY.md` / `GLOSSARY.fr.md` | A row *Effects strip* (*bandeau d'effets* — *barre des effets* being the effects toolbar's) |
| `SHORTCUTS.md` / `SHORTCUTS.fr.md` | § Mouse Over the Grid: a click on a strip's icon |
| `README.md` / `README.fr.md` | One line in the features where the effects are described |
| `Resources/Strings.resx` / `Strings.fr.resx` | `UiEffectsStripMore` (`+{0}`, the chip) and `UiDescOff` (an effect off away from its default) |

---

## Implementation Log

Which delivery steps are done, and in which iteration. A step that does not apply
says so rather than staying blank.

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 4, 5, 6, 7, 8 | 2026-11-20 | `ActiveEffects`, `LookPreset.Line`, `UiIcons.Effect`, `GridPreview.EffectsStrip.cs`, `MainForm` wiring; struck icons and Ctrl + click toggle |
| Unit tests | 4, 7, 8 | 2026-11-20 | `ActiveEffectsTests` — 14 tests, passing |
| README | 4, 6, 7, 8 | 2026-11-20 | `README.md` / `.fr.md`, `RULES.md` § Effects Strip, `GLOSSARY.md` / `.fr.md`, `SHORTCUTS.md` / `.fr.md` |

---

## Q&A Log

Questions asked by the agent during design, with user responses.

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Which shape among the mockups A (strip always), B (strip on hover), C (count pill), D (tooltip only)? | B — strip on hover | 2026-11-20 |
| 2 | Which effects count as on? | Those differing from their default state (the Background only when it differs, not the arrival zoom) | 2026-11-20 |
| 3 | Which targets carry it? | Cells, layers and the background image | 2026-11-20 |
| 4 | Straightforward or tricky? | Straightforward | 2026-11-20 |
| 5 | Does the selected cell keep its strip when not hovered? | Yes, the selected target too | 2026-11-20 |
| 6 | Click on an icon: selects the target and that effect's tab, or readout only? | Selects the target and the tab | 2026-11-20 |
| 7 | Icon tooltip: name and key values, name only, or none? | Name and key values | 2026-11-20 |
| 8 | Narrow cell, many effects: wrap, or cut with `+N`? | Cut with `+N` | 2026-11-20 |
| 9 | Turned layer: strip on the upright rectangle, or turned with the box? | The upright rectangle | 2026-11-20 |
| 10 | Background image outside its edit view: a strip somewhere, or edit view only? | Canvas top-left while the Grid background tab is selected | 2026-11-20 |
| 11 | A layer's Background off with changed settings: shown or not? | Only when on | 2026-11-20 |
| 12 | A key showing every strip at once, or hover only for now? | Hover only for now | 2026-11-20 |

---

*Last updated: 2026-11-20*
