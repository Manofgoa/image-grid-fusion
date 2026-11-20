# Surface Cascade — Full Preview

> Working document — a checkbox of the transport playing every surface one after the other in the preview,
> instead of the active surface looping alone.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

With the Surfaces global effect on and several surfaces, the preview **loops the active surface alone**; the
sequence plays only after Play pressed **from a pause**, a click or a drag on the timeline, or a range handle dragged
(`MainForm.EnterSequence`, origin: `workfiles/20261106-surface-cascade.md` § Activation and Preview). Many actions
send it back to the active surface alone (`LeaveSequence`, `SwitchSurface`, `AddSurface`, `DeleteSurface`,
`MoveSurface`, the effect's checkbox). Since the preview already plays at start-up, Play only pauses: the user sees
the current surface repeating and has no evident way to watch the whole sequence.

This workfile replaces that **implicit mode** with an **explicit checkbox** in the transport, the one route to the
sequence in the preview.

Components: `UI/MainForm.Surfaces.cs` (`_playsSequence`, `CurrentPlan`, `EnterSequence`, `LeaveSequence`,
`FollowSurface`, `SwitchSurface`), `UI/MainForm.cs` (the transport row, `_rangeControls`, `TogglePlayback`,
`MoveRangeHandle`, the timeline's `Seeking`), `UI/AnimationPlayer.cs` (`SurfacePlan`, `PlaysSequence` — unchanged),
the resources (`Strings.resx`, `Strings.fr.resx`), `SHORTCUTS.md` if a key is added, RULES.md § Surface Cascade,
GLOSSARY (both languages), README (both languages).

---

## The Checkbox

- **Where**: the transport, on the range's line (`_rangeControls`), after **Keep range** / **Fit to soundtrack**
  (Q&A 1). No icon, like Keep range: RULES.md § Icons gives none to a checkbox.
- **Its label**: **All surfaces** / **Toutes les surfaces** (Q&A 5), its tooltip saying the preview plays the surfaces
  one after the other, as the exported video does.
- **Unchecked, the timeline** still shows the whole sequence: a click or a drag outside the active surface's span
  **makes the surface clicked the active one**, looping alone, the clock where it was clicked (Q&A 8); inside the
  span, it seeks within the active surface. A range handle dragged goes the same way (`MainForm.SeekTimeline`).
- **Checked**: the preview plays the **sequence** — the surfaces one after the other, the active surface following
  the clock (`SurfaceReached` → `FollowSurface`, as today). **Unchecked**: the active surface loops alone.
- It replaces the implicit entries: **Play from a pause, a click or a drag on the timeline and a range handle no
  longer enter the sequence** (`EnterSequence` removed from `TogglePlayback`, `Seeking`, `MoveRangeHandle`).
- **Its default** (Q&A 3): **checked as soon as there are two surfaces**; the user may uncheck it, and that choice is
  kept while the count stays above one. **Each time the count goes from one to two it is checked again** (Q&A 9);
  back to one surface, it is unchecked — whatever changed the count: Add, Duplicate, Delete, or an undo step put back
  (`Composition/SurfaceSequence.AfterCount`). Turning the Surfaces effect off and on keeps it.
- `_playsSequence` becomes the checkbox's state; `CurrentPlan` keeps reading it with `_surfaces.Count > 1`.

---

## Editing While Checked

- **An edit pauses the sequence on the edited surface** (Q&A 2): the checkbox stays checked, the preview pauses
  (the global pause, RULES.md § Transport) where it stands, on the active surface; **Play** resumes the sequence from
  there.
- **Every change of the composed state is an edit** (Q&A 6): images, looks, layout, separators, global effects,
  layers, the range — one hook: `GridHistory.Changing`, raised by the history's poll (every 100 ms) as soon as the
  captured state differs, before the step settles, so a new route is covered by itself (`MainForm.PauseSequenceOnEdit`).
  Not edits: a change of the active surface (`GridState.Equals` compares every surface whichever is active), a step put
  back by an undo or a redo (the history sets it itself), the decisions on the people (`GridChange.ChangesGrid`).
- `FollowSurface`'s guards stay (no switch under a gesture, a button held, a colour dialog or an edit view).
- **A click on a surface's button** is a selection, not an edit (Q&A 7): the clock goes to that surface's start in the
  sequence, playing or paused as it was.
- **Add**, **Duplicate**, **Delete** and a **move** are edits — paused on the new active surface's start
  (`MainForm.SeekActiveSurfaceStart`).

---

## State and Lifecycle

- **Out of the undo history**, like the playback position and its pause (RULES.md § Undo History); not persisted.
- **Unchecked by the Global toolbar's Reset and Clear all** — both leave one surface.
- **Locked while exporting**, like Keep range.
- With the Surfaces effect **off** or **one surface**: **disabled**, always shown so nothing in the transport moves,
  its tooltip saying why (Q&A 10), as a tab's disabled checkbox does (RULES.md § Effects Toolbar). A disabled control
  takes no mouse: the reason is shown by the row it stands in (`_rangeControls`' MouseMove) while the cursor is over it.
- The export is unchanged: it always plays the whole sequence (`GridExport.RenderSequence`).

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| The default rule: the checkbox state after the surface count changes (1 → 2 checks it, a user's uncheck kept while above one, back to one unchecks) — a pure helper extracted from `MainForm` | `tests/ImageGridFusion.Tests/Composition/SurfaceSequenceTests.cs` | Create |
| The rest — the transport wiring, the pause on edit — is WinForms glue `MainForm` holds, not unit-tested in this repository; checked by hand at delivery | — | — |

---

## Open Questions

- [x] ~~Label: **All surfaces** / **Toutes les surfaces**, or **Full preview** / **Aperçu complet**?~~ → **All
  surfaces** / **Toutes les surfaces** (Q&A 5)
- [x] ~~Which edits pause the sequence?~~ → every change of the composed state (Q&A 6)
- [x] ~~While checked, a click on a surface's button?~~ → the clock goes to that surface's start, playing or paused as
  it was (Q&A 7)
- [x] ~~Unchecked, a click or a drag on the timeline outside the active surface's span?~~ → the surface clicked
  becomes the active one, looping alone (Q&A 8)
- [x] ~~The default rule: checked each time the count goes from one to two, or once per session only?~~ → each time
  the count goes from one to two (Q&A 9)
- [x] ~~With the Surfaces effect off, or one surface: disabled or hidden?~~ → **disabled**, a tooltip saying why
  (Q&A 10)

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-20

User request: the surface cascade should be watchable in full in the preview — today it repeats the current surface;
maybe a checkbox. Scoping answered (Q&A 1–4): a checkbox in the transport, an edit pauses the sequence on the edited
surface, checked as soon as there are two surfaces, a straightforward subject. Proposed: the checkbox the one route to
the sequence (Play and the timeline no longer enter it), out of the undo history, reset with the surfaces, locked while
exporting. Six questions open.

### Iteration 2 — 2026-11-20

Q&A 5–8 answered: the label **All surfaces** / **Toutes les surfaces**; every change of the composed state pauses the
sequence; a surface's button moves the clock to its start, the play state kept; unchecked, a click on the timeline
outside the active span makes the surface clicked the active one. Two questions left: the default rule's trigger and
the checkbox with the effect off or one surface.

### Iteration 3 — 2026-11-20

Q&A 9–10 answered: checked again each time the count goes from one to two; disabled, with a tooltip, while the effect
is off or holds one surface. No question left. Still proposed, carried into the go: Add, Duplicate, Delete and a move
pause on the new active surface's start; out of the undo history; unchecked by the Global Reset and Clear all; locked
while exporting.

### Iteration 4 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree (`feature/surface-cascade-full-preview`). The scope is
the design as it stands at Iteration 3, the proposals carried into it included.

### Iteration 5 — 2026-11-20 — 🧭 Implementation choices

- **The edit hook is the undo history's poll**: `GridHistory.Changing`, raised as soon as the captured state differs —
  within 100 ms, before the step settles —, never for a step put back. The decisions on the people left out
  (`GridChange.ChangesGrid`): they are the file explorer's, not the grid's. The range counts as an edit: a range handle
  dragged while checked pauses the sequence once released.
- **Undo and redo do not pause**: the history sets the restored step itself, so no `Changing` is raised.
- **The default rule also follows an undo or a redo** changing the count (`RestoreDeck` → `SurfaceSequence.AfterCount`):
  a step putting back two surfaces from one checks it.
- **Turning the Surfaces effect off and on keeps the checkbox** — it was reset to the active surface alone before; the
  checkbox, disabled while the effect is off, shows the state it comes back with.
- **A range handle dragged while unchecked** switches surface like the timeline (`SeekTimeline`), where it entered the
  sequence before.
- **No icon** on the checkbox: RULES.md § Icons lists no checkbox, and Keep range has none — the design said *its icon
  per RULES.md § Icons*.
- **The disabled checkbox's reason** is shown by the row's MouseMove, a disabled control taking no mouse in WinForms.
- `EnterSequence` and `LeaveSequence` removed: an image added or removed no longer gives back the active surface alone
  — checked, it pauses the sequence like any edit.
- No project rule broken.

---

## Implementation Log

Which delivery steps are done, and in which iteration. A step that does not apply
says so rather than staying blank.

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 4, 5 | 2026-11-20 | `GridHistory.Changing`, `Composition/SurfaceSequence`, the checkbox in `MainForm.Surfaces.cs` / `MainForm.cs`, texts in both resource files |
| Unit tests | 4 | 2026-11-20 | `SurfaceSequenceTests`, 6 tests passing |
| README | 4 | 2026-11-20 | § Surfaces › The preview, English and French |
| RULES.md / GLOSSARY | 4 | 2026-11-20 | RULES.md § Surface Cascade; *All surfaces* added, *Transport* and *Active surface* updated, both languages |
| SHORTCUTS | 4 | 2026-11-20 | Not applicable: no key or mouse gesture added — Space and the timeline keep their rows |

---

## Q&A Log

Questions asked by the agent during design, with user responses.

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Where does the control playing every surface in the preview go? | A checkbox in the transport | 2026-11-20 |
| 2 | Checked, what happens when a surface is edited while it plays? | The sequence pauses on the edited surface, the box staying checked | 2026-11-20 |
| 3 | The checkbox's default state? | Checked as soon as there are two surfaces | 2026-11-20 |
| 4 | The subject's depth? | Straightforward — one exploration pass | 2026-11-20 |
| 5 | Label? | **All surfaces** / **Toutes les surfaces** | 2026-11-20 |
| 6 | Which edits pause the sequence? | Every change of the composed state | 2026-11-20 |
| 7 | A click on a surface's button while checked? | The clock goes to that surface's start, playing or paused as it was | 2026-11-20 |
| 8 | A click on the timeline while unchecked? | The surface clicked becomes the active one, looping alone | 2026-11-20 |
| 9 | The default rule's exact trigger? | Each time the count goes from one to two | 2026-11-20 |
| 10 | Surfaces off or one surface: disabled or hidden? | Disabled, a tooltip saying why | 2026-11-20 |

---

*Last updated: 2026-11-20*
