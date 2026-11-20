# Slider Exact Value

> Working document — typing an exact value for an option slider: a click on its value turns it into a
> field where the number is typed in the unit shown.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

Every option slider of the app is a `StepSlider` (`UI/StepSlider.cs`, a `TrackBar`) beside a value label —
`Opacity: 50 %`, `Angle: +45°`, `Speed: ×1.5`. Reaching an exact value means aiming with the mouse, the
wheel or the arrow keys. The user wants to **type it**: a click on the value turns it into a small field,
the number typed in the unit shown.

Origin: the UI ergonomics review of the parent session *Ergonomie des outils dans les effets*, one
sub-session per subject.

**Agreed in the scoping batch (2026-11-05)**:

- **Opened by a click on the value**, a single click.
- **Edited in place**: the value turns into a text field at the same place, the caption and the unit kept
  around it; nothing around it moves.
- **Every slider** of both options toolbars — the cell effects', the Global one's, the text layers'
  settings — through **one mechanism**, never per slider.

What the code holds today (read in the exploration):

- `OptionSlider(min, max, largeChange, controlStep)` (`UI/MainForm.cs`) returns a bare `StepSlider`; it
  knows no label. Each slider has its own label field (`_backgroundOpacityLabel`, `_blurIntensityLabel`…)
  holding **the caption and the value in one text** (`Opacity: 50 %`), set by the slider's `ValueChanged`
  and by `UpdateEffects`. No label carries two values; no label is shared.
- **Two kinds of value label since the options toolbar layout** (`workfiles/20261104-options-toolbar-layout.md`,
  merged in `73b8564`): in the tabs laid out as feature lines — Background, Frames, Layers so far — the label
  is a **`SliderCaption`** (`UI/FeatureLines.cs`) inside a `SliderBox`, drawn **above** its slider, the name at
  the left and the value at the right (Lines layout), or **inline** after it (Grid layout, the Layers); its
  **`ValueBounds`** gives where the value is drawn, in either case — added for this field (`3440d03`) — and its
  `Parts` splits name and value at the first `": "`, the French space before the colon trimmed. The other tabs
  keep a plain `Label`, `Name: value` after the slider.
- **The UI is in English or French** (RULES.md § UI Language): the labels' texts come from
  `Resources/Strings.resx` / `Strings.fr.resx` (`Mélange : 40 %`), their numbers formatted in the UI culture
  (`0,5 s` in French, `Resources/Texts.Number`), and *a number the user types is read in the UI culture or the
  invariant one*.
- A slider's change goes `ValueChanged` → `ChangeLook(effect, …)` → `look.TurnOn(effect)` → the preview:
  setting `slider.Value` from code takes the same route, the effect activated with it.
- The undo history commits a step once the state has settled (~300 ms, no mouse button held, not
  `InGesture`): one value applied once is one step by itself.
- `UI/FrameField.cs` (the Frames' trim and starting point) is the app's typed-number pattern: digits only,
  **Enter** applies, **Escape** puts the value back, **focus loss** applies, out of range **clamped**,
  ↑ ↓ and the wheel step; `MainForm.ProcessCmdKey` leaves Ctrl+Z, Ctrl+V… to it while it is focused
  (`IsEditingFrameField`).

---

## The Gesture

- **A click on a slider's value label** opens its field. The label shows an I-beam cursor while hovered,
  and a **tooltip** says what the click does and the bounds in the unit shown — `Click to type a value (0 to
  100 %)`, `Cliquer pour taper une valeur (0 à 100 %)` — one text with its bounds as placeholders, in both
  `.resx` files. The click area is the **whole
  caption** — its name included, `Opacity` at the left above the slider as much as `100 %` at its right —
  the field still opening over the value (`ValueBounds`).
- A **disabled** slider's label (Edges and Blend without an extending fill, Tolerance outside Plain, Speed
  while frozen, a Cutout amount without its treatment, the gradient Angle unless Linear…) opens nothing.
- **From the keyboard**: **F2** or **Enter** on a focused slider opens its field — neither key does anything on
  a slider today. No collision with the effect tabs' shortcuts (`workfiles/20261120-effect-tab-shortcuts.md`:
  Alt + letter, Alt + Shift for the Global tabs; the focus inside the options out of its scope).
- **Opening the field changes nothing**: the effect is not turned on, no step is made. Only a value applied
  is an option acted on (§ Applying).

## The Field

- A **text box laid over the value** — over `SliderCaption.ValueBounds` — in the label's font, the name and
  the unit still showing around the number: above the slider `Opacity      [50 ] %`, inline
  `Opacity: [50 ] %`. It **floats over the options row**, never inserted into its flow, so nothing moves while
  it is open. Its width fits the widest value of the slider's range; above the slider it grows leftwards from
  the number's right edge, over the space between the name and the value; inline it starts just before the
  number, over the `: `, and grows rightwards.
- **Every value label becomes a `SliderCaption`**, the tabs not migrated yet included — inline there, drawn as
  the plain label it replaces — so the field has **one** place to lie over, `ValueBounds`, whatever the tab's
  layout, and a tab migrated later keeps its field without a change.
- Opened with **its whole text selected**, so typing replaces it.
- **The number is read where it stands in the value** (`SliderCaption.Parts`: a sign, digits, a decimal part),
  the unit being what surrounds it — so every existing formatter (`OpacityText`, `SignedPercentText`,
  `HueText`, `CycleText`…) keeps making the label's text, in both languages, and a new one works by itself.

## Reading What Is Typed

- **The unit shown** is what is typed: `45` for `Angle: +45°`, `1.5` for `Speed: ×1.5`, `0.5` for
  `Duration: 0.5 s` — never the slider's raw position (tenths, a log scale, a negated value).
- **Lenient**: `.` or `,` as the decimal separator, in English as in French — the UI culture's or the
  invariant one, as RULES.md § UI Language says; a leading `+` optional; the unit typed with the number
  (`50%`, `45°`, `×1.5`, `x1.5`, `1.5 s`, `1,5 s`) and spaces ignored.
- **The field shows the number as the label does**, in the UI culture: `0,5` in French, `0.5` in English.
- **Not a number** (empty, letters): refused — the value is put back, nothing applied.
- **Out of the range shown**: **clamped** to the bounds, as the Frames and Format fields do (`150` → `100 %`).
- **The angles wrap round** — Rotate's angle, Hue, the fills' gradient Angle: `270°` → `−90°` (Rotate, Hue),
  `400°` → `40°` (gradient); every other value is clamped.
- **Finer than the slider's grain**: brought to the nearest value the slider holds — a tenth of a second,
  Speed's 0.25, the Cutout's 0.02 — but the **zoom**, applied exactly.
- **The Cutout's Grow, Soften and Gaps show 2 decimals** (`GrowText`, `SoftenText`, `GapsText`: `1.04 %`), so
  every position of their slider reads apart and a typed `0.05` shows as kept.

## Applying

- **Enter** or **focus loss** (a click elsewhere) applies the value and closes the field, Enter giving the
  focus back to the slider; **Escape** closes it, the value put back — unlike the Frames fields, which stay
  focused after Enter.
- Applied through **the slider's own route**: its value set from the typed one, so `ValueChanged` →
  `ChangeLook` turns the effect on and updates the preview, the label and the undo history exactly as a drag
  does (RULES.md § Options Toolbar: *acting on any option activates the effect*). The zoom goes through its
  exact path (`ApplyZoom`), the slider's thumb rounded as for an exact wheel zoom.
- **One undo step** per value applied: it is applied once, and the history commits it when it settles. No
  gesture flag is needed.
- **The same value** as the one shown applies nothing (no step, the effect not turned on).
- While the field is focused, `MainForm.ProcessCmdKey` leaves its editing keys to it — Ctrl+Z, Ctrl+Y,
  Ctrl+V, Ctrl+C, Delete, Escape — as for the Frames fields (`IsEditingSliderValue` beside
  `IsEditingFrameField`); Space already skips a text box.
- **↑ ↓ and the wheel in the field change nothing**: the field is for typing, the slider beside it steps —
  unlike the Frames fields.
- **A click anywhere else** — another cell, another control, the window's frame — applies the value **before that
  click acts**: the field watches the app's mouse presses while open (a message filter), since the preview does not
  always take the focus. Left by the keyboard (Tab), it applies once the focus has moved.
- **Its options hidden** — another tab selected, by a click or Alt + letter (which works in a text field) — the
  field applies its value and closes first. **Disabled** while open — an export locking the toolbars — it closes
  applying nothing, so the export keeps the settings it started with.
- **Applied only when typed in**: a field opened and left untouched applies nothing, so a wheel on the slider while
  it is open is never undone by it.

## The Sliders and Their Conversions

Every slider with a value label, read from the code. *Shown* is what the label shows and what is typed; the
conversion is from the shown number to the slider's value.

| Sliders | Shown | Range shown | Shown → slider | Note |
|---|---|---|---|---|
| Percent sliders: Background Opacity, Edges, Blend; Blur Intensity; Cutout Tolerance and its 4 amounts (Opacity, Color, Blur, Pixels); Volume; Soundtrack volume; Grid background Opacity; the fills' second Opacity (×2); Background image Opacity; text layer opacities (×4) | % | 0–100 (Volumes 0–200) | same | Blur Intensity is written `50%`, without the space the others have |
| Borders Opacity | % | 10–100 | same | |
| Seams Depth | % | 1–50 | same | |
| Text layer Outline width / Shadow size | % | 2–20 / 2–30 | same | |
| Colors: Saturation, Brightness, Contrast | % signed | −100–+100 | same | |
| Colors: Hue | ° signed | −180–+180 | same | Circular |
| Rotate: Angle | ° signed | −180–+180 | same | Circular; −180 and +180 are one look |
| Fills' gradient Angle (×2) | ° | 0–359 | same | Circular |
| Zoom; Background image Zoom | % | 10 – the app's max zoom (2000 by default) | 100 × log2(z / 100), dead zone ±4 | Applied **exactly** through `ApplyZoom`; the label shows the zoom in force, not the thumb |
| Animations: Back and forth | s | 1–30 | negated | |
| Fade Duration; Cascade Pause | s, 1 decimal | 0.1–5 / 0–3 | ×10 | |
| Borders Thickness | %, 1 decimal | 0.1–6 | ×10 | |
| Frames: Speed | ×, up to 2 decimals | 0.25–4 | ÷0.25 | Snapped to 0.25 (`FramesEffect` already rounds) |
| Cutout: Grow; Soften; Gaps | %, 2 decimals (1 today) | −2–+2 / 0–2 / 0–2 | ÷0.02 | Their labels move to 2 decimals, the slider's grain (0.02) |

**Out of scope**: the Frames' starting point and trim sliders — they have no value label, their typed fields
(`FrameField`) exist already.

## Mechanism

One description per slider, one field for every one — never a field built per slider.

- **`SliderValue`** (new, `UI/`): what a slider's shown value is — from the slider's value to the number shown
  and back, its range shown, its decimals, circular or not, and an optional **exact apply** (the zoom's).
  Declared where the slider is built, beside its label. The plain percent sliders share one default
  description (shown = slider value), so most sliders declare nothing more than their label.
- **`ValueField`** (new, `UI/`): the floating text box. `ValueField.Attach(caption, slider, sliderValue)`, on
  the slider's `SliderCaption`, makes it clickable (cursor, tooltip), opens the field over `ValueBounds` on a
  click, reads, converts, bounds and applies the value through the slider (or the exact apply), and closes.
  One instance shared by the whole window: one field open at a time.
- **The labels not migrated yet** change type from `Label` to `SliderCaption`, inline (`Above` false), their
  text and their place unchanged — what the layout run did for its three tabs.
- **A new slider** declares its `SliderValue` and attaches its caption: RULES.md says so (§ Rules and Docs).
- **New texts** — the tooltip, any message — go into `Strings.resx` and `Strings.fr.resx` in the same commit
  (RULES.md § UI Language).

## Rules and Docs

- **RULES.md § Options Toolbar** gains a **Typed Values** part: every option slider's value takes a typed
  number through `ValueField`, over its `SliderCaption.ValueBounds` — the unit shown, lenient reading in both
  languages, the bounds (as answered), Enter / focus loss / Escape, one undo step, the effect activated as by
  any option; every value label is a `SliderCaption`; a new slider declares its `SliderValue`. § Feature Lines'
  *A slider* bullet points to it.
- **SHORTCUTS.md / SHORTCUTS.fr.md § Options**: a click on a slider's name or value; F2 or Enter on a slider;
  Enter and Escape in a slider's value field — in the same commit as the code.
- **GLOSSARY.md / GLOSSARY.fr.md**: *Value field* (*champ de valeur*); the French docs quote the UI labels as
  the French UI shows them.
- **README.md / README.fr.md**: only if they describe the sliders' gestures — they link to SHORTCUTS.md
  otherwise (§ One place per fact).
- **TODO-FEATURES.md**: no row matches this work.

---

## Test Impact

No test project in this repository (CONTRIBUTING.md: *check a change by hand in the running app*): no unit
test is created or updated. The run checks by hand:

| Behaviour to check | Where | Create / Update |
|---|---|---|
| A click on the value of a percent slider, a signed one, a seconds one, Speed and the Zoom opens the field over the number, its text selected; nothing moves | The running app | Manual check |
| Typing `37`, `37 %`, `0,5`, `0.5`, `+45` applies the value in the unit shown, in English and in French; the label and the slider follow; the effect turns on | The running app | Manual check |
| The field lies over the value in a feature-lines tab (above the slider, and inline in the Layers' Grid) and in a tab not migrated (inline) | The running app | Manual check |
| A typed zoom (`137`) is applied exactly; a typed Speed (`1.3`) snaps to 1.25 | The running app | Manual check |
| Out of range clamped, `270` in Rotate gives `−90°`, not a number refused, Escape puts the value back, Enter and a click elsewhere apply and close | The running app | Manual check |
| F2 and Enter on a focused slider open its field; Alt + letter while it is open applies and closes it | The running app | Manual check |
| The value labels' tooltip gives the bounds, in English and French; the Cutout's edges show 2 decimals | The running app | Manual check |
| One Ctrl+Z after a typed value undoes it whole; Ctrl+Z in the field undoes the typing only | The running app | Manual check |
| A disabled slider's value opens nothing; Global and text layer sliders work alike | The running app | Manual check |

---

## Open Questions

- [x] ~~1. **The click area**: the whole caption — its name included, `Opacity` at the left above the slider as
  much as `100 %` at its right, a larger target — or the value only (`ValueBounds`)?~~ → The whole caption
- [x] ~~2. **Out of range**: clamped to the bounds (as the Frames and Format fields do), or refused (the value
  put back)? And the **angles** (Rotate, Hue, gradient Angle): wrapped round (`270°` → `−90°`), or clamped
  like the others?~~ → Clamped; the angles wrapped round
- [x] ~~3. **Applying and closing**: Enter and focus loss apply and close the field, Escape closes it and puts
  the value back — or Enter applies and keeps the field open, as the Frames fields do?~~ → Enter applies and
  closes, the focus back on the slider
- [x] ~~4. **↑ ↓ and the wheel in the field**: step the value by the slider's small step (Ctrl ×5), applied at
  once as in the Frames fields, or nothing (the slider is right beside it)?~~ → Nothing
- [x] ~~5. **From the keyboard**: a key on a focused slider opens its field — F2, Enter, both — or none?~~ → F2
  and Enter; checked against `workfiles/20261120-effect-tab-shortcuts.md`: no collision
- [x] ~~6. **The Cutout's Grow, Soften and Gaps**: their slider holds 0.02 steps, their label shows 0.1 — five
  positions read the same. Show **2 decimals** (`1.04 %`), so a typed `0.05` shows as kept, or keep 1 decimal
  and round what is typed to the tenth?~~ → 2 decimals
- [x] ~~7. **A tooltip on every value label** saying the click and the bounds — `Click to type a value (0 to
  100 %)` — or the I-beam cursor alone?~~ → The tooltip, with the bounds
- [x] ~~8. **The overlap with the options toolbar layout**: this design attaches to the value's label, whatever
  its place; whichever run ships second adapts to the other. Leave a note in the shared notes folder and tell
  the *Disposition des barres d'options* session, or wait for its delivery before implementing this one?~~ →
  Moot: the layout was merged into main (`73b8564`) with `SliderCaption.ValueBounds` made for this field
  (`3440d03`); the field lies over it (§ The Field). See Iteration 2.

---

## Design Iterations

### Iteration 1 — 2026-11-05

Initial design. Agreed in the scoping batch: opened by a click on the value, edited in place, every slider of
both options toolbars and the text layers, a two-pass exploration. Read from the code: labels hold the
caption and the value in one text, with no common pairing to their slider; a slider's value set from code
takes the drag's route (activation, undo); `FrameField` gives the keys' pattern; 33 sliders, most a plain
percent, a few with a conversion (zoom log2, negated cycle, tenths, Speed's 0.25, the Cutout's 0.02).
Proposed: one `SliderValue` description per slider and one floating `ValueField` reading the number in the
label's own text; the unit shown typed, read leniently; the zoom applied exactly. Eight open questions.

### Iteration 2 — 2026-11-20

Brought up to date with what was merged meanwhile, at the user's request, before the open questions are asked:

- **The options toolbar layout** (`73b8564`): the Background, Frames and Layers sliders now sit in a `SliderBox`
  with a `SliderCaption`, its value drawn above the slider at the right (or inline in the Layers' Grid), and
  `SliderCaption.ValueBounds` was added for this field (`3440d03`). The field now lies over `ValueBounds`, and
  every value label of the other tabs becomes an inline `SliderCaption`, so there is one attach point. Open
  question 8 is moot; question 1 is reworded for a caption whose name and value stand apart.
- **The French translation** (RULES.md § UI Language): the labels are French in a French UI (`Mélange : 40 %`),
  numbers in the UI culture; a typed number is read in the UI culture or the invariant one, the field shows it
  as the label does, new texts go into both `.resx` files.
- Open question 5 notes the parallel session on the effect tabs' keyboard shortcuts.

### Iteration 3 — 2026-11-20

Open questions 1 to 4 answered as recommended: the **whole caption** opens the field; a value out of range is
**clamped**, the **angles wrapped** round; **Enter applies and closes** the field, the focus back on the slider,
Escape puts the value back; **↑ ↓ and the wheel do nothing** in the field. § The Gesture, § Reading What Is
Typed and § Applying updated.

### Iteration 4 — 2026-11-20

Open questions 5 to 7 answered as recommended: **F2 and Enter** on a focused slider open its field; the Cutout's
Grow, Soften and Gaps show **2 decimals**; every value label gets a **tooltip** with the bounds. Checked against
the effect tab shortcuts' workfile: no key collides, but Alt + letter works in a text field — so the field
applies and closes whenever its options are hidden (§ Applying). Every open question is answered.

### Iteration 5 — 2026-11-20 — ✅ Implemented

The go given: code, unit tests and documentation, in the worktree `.claude/worktrees/slider-exact-value` on
`feature/slider-exact-value`. The design above is the frozen scope.

### Iteration 6 — 2026-11-20 — 🧭 Implementation choices

Choices the run took where the design said nothing, or where it could not work as written:

- **Export while open** — the design said *applies and closes*; an export locks (disables) the toolbars before the
  field can apply, and a value applied then would change a setting under a running export. The field closes
  **applying nothing** when its caption is disabled (§ Applying).
- **A click elsewhere applies before it acts**, through a message filter on the app's mouse presses: the preview does
  not always take the focus, so a focus loss alone would let a click select another cell first, and the value land on
  it. Left by Tab, the field applies once the focus has moved (deferred, never during the focus change).
- **Applied only when typed in** (`TextBox.Modified`): a field opened and left untouched applies nothing, so it never
  undoes a wheel on the slider made meanwhile. The *same value* test compares the typed number with the one the
  caption showed when the field opened, to its decimals.
- **Inline, the field starts over the `: `** before the number and grows rightwards; above the slider it grows
  leftwards from the number's right edge. The unit stays visible in both.
- **The tooltip** reads `Click to type a value (0 to 100 %)` — the bounds written as the caption writes its number
  (its decimals, its sign, `×` before Speed's), the unit after the upper one — `ValueFieldTip` in both `.resx`.
- **One field for the app**: `ValueField` is a static class, its open box a `TextBox` added to the form over the
  caption; `SliderValue` presets `Plain`, `Angle` (turn 360), `Negated`, `Scaled(step)`, `Zoom(exact)`. The fills'
  Angle and second Opacity attach in `FillControls`' constructor, every other slider in `MainForm.AttachValueFields`.
- **The zooms' exact routes**: `MainForm.ApplyTypedZoom` (the cell's, as the slider's wheel does) and
  `ApplyTypedBackgroundImageZoom` (the Grid background image's), the thumb rounded under `_syncingEffects`.
- **README**: a *Typed values* bullet beside the sliders' wheel steps, in both languages — the README describes the
  sliders' gestures, linking to SHORTCUTS.md for the keys.
- **Checked by hand in the app** (driven by the agent): an inline Global slider (Borders' Opacity: `37` + Enter, the
  Borders turned on; Thickness: `2,5` then a click elsewhere, `99` clamped to 6.0, Escape), and a feature-lines slider
  opened from its name (Background's Opacity, `50`); the tooltip with its bounds. **Not checked by the agent**: the
  zooms' exact value, an angle wrapping, F2 / Enter on a slider, the French UI, the Layers — the automated clicks were
  stopped once the user was using the screen.
- No project rule broken.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 5 | 2026-11-20 | `UI/ValueField.cs`, every value label a `SliderCaption`, the Cutout's edges at 2 decimals (`4259d5d`, `00494d1`) |
| Unit tests | — | — | No test project in the repository; checked by hand (Iteration 6) |
| RULES.md | 5 | 2026-11-20 | § Options Toolbar › Typed Values (`9e6525b`) |
| SHORTCUTS.md / .fr.md | 5 | 2026-11-20 | § Options, with the code (`00494d1`) |
| GLOSSARY.md / .fr.md | 5 | 2026-11-20 | *Value field* (`f946b8e`) |
| README.md / .fr.md | 5 | 2026-11-20 | *Typed values* bullet (`8a8aadc`) |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | How is the field opened? | A click on the value | 2026-11-05 |
| 2 | What shape is the field? | Edited in place | 2026-11-05 |
| 3 | Which sliders? | Every one, cell effects, Global and text layers | 2026-11-05 |
| 4 | Depth of the exploration? | Tricky: scout, then deepen | 2026-11-05 |
| 5 | Open question 1 — the click area? | The whole caption | 2026-11-20 |
| 6 | Open question 2 — out of range, and the angles? | Clamped; the angles wrapped round | 2026-11-20 |
| 7 | Open question 3 — applying and closing? | Enter applies and closes | 2026-11-20 |
| 8 | Open question 4 — ↑ ↓ and the wheel in the field? | Nothing | 2026-11-20 |
| 9 | Open question 5 — a key to open the field from a focused slider? | F2 and Enter | 2026-11-20 |
| 10 | Open question 6 — the Cutout's Grow, Soften and Gaps: 2 decimals? | 2 decimals | 2026-11-20 |
| 11 | Open question 7 — a tooltip on every value label? | Yes, with the bounds | 2026-11-20 |
| 12 | Go: scope and where? | Code, unit tests and documentation; in a worktree | 2026-11-20 |

---

*Last updated: 2026-11-20*
