# Effect Tab Shortcuts

> Working document — keyboard shortcuts reaching the effect tabs and the Global toolbar's tabs.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

Today a tab of the effects toolbar or of the Global toolbar is reached with the mouse only. This workfile gives
every tab a **keyboard shortcut**: **Alt + a letter** of its label, the way Windows menus and buttons work.

- **Scope**: the 12 cell effect tabs (`ImageEffect`) and the 8 Global toolbar tabs (`GlobalEffect`: Format,
  Soundtrack, Fade, Borders, Seams, Grid background, Cascade, Layers).
- **What a shortcut does**: it **selects** the tab, exactly as a click on the tab outside its checkbox does —
  its options show, the effect's on / off is left alone (RULES.md § Effects Toolbar: selecting activates nothing).
- **Out of scope**: turning an effect on or off from the keyboard, moving the focus into the options, any other
  control of the options toolbars.

Components: `UI/EffectTabs.cs` (drawing the tabs, their tooltip), `UI/MainForm.cs` (`ProcessCmdKey`, the tabs'
`TabClicked` handlers, `EffectTitle` / `GlobalEffectTitle`), `Resources/Strings.resx` / `Strings.fr.resx`,
`SHORTCUTS.md` / `SHORTCUTS.fr.md`.

---

## Keys

- **Cell effect tabs: Alt + letter.** **Global tabs: a second modifier + letter** — a distinct modifier is needed:
  with 20 tabs, a single set of letters cannot stay inside every label (in English, every letter of *Format* is
  already taken by a cell effect). The modifier proposed is **Alt + Shift**:
  - **Ctrl + Alt is ruled out**: on an AZERTY keyboard it is AltGr, which types characters (AltGr + E → €) in a
    text field.
  - Alt + Shift alone switches the input language when Windows is set so; Alt + Shift + a letter does not.
  - *(Open question 1.)*
- **The letter belongs to the label, in the UI language**: the labels are translated (*Crop* / *Recadrage*), so each
  language has its own letters, each one a letter of the label shown. A letter is unique within its toolbar, in
  each language. Letters proposed *(open question 2)*:

  | Tab | English | Letter | French | Letter |
  |---|---|---|---|---|
  | Background | Background | **B** | Fond | **F** |
  | Crop | Crop | **C** | Recadrage | **R** |
  | Cutout | Cutout | **T** | Détourage | **D** |
  | Upscale | Upscale | **U** | Agrandissement | **G** |
  | Zoom | Zoom | **Z** | Zoom | **Z** |
  | Animations | Animations | **A** | Animations | **A** |
  | Rotate | Rotate | **R** | Rotation | **O** |
  | Flip | Flip | **F** | Miroir | **M** |
  | Frames | Frames | **M** | Lecture | **L** |
  | Colors | Colors | **O** | Couleurs | **C** |
  | Blur | Blur | **L** | Flou | **U** |
  | Volume | Volume | **V** | Volume | **V** |
  | *Global, with the second modifier* | | | | |
  | Format | Format | **F** | Format | **F** |
  | Soundtrack | Soundtrack | **S** | Bande son | **B** |
  | Fade | Fade | **D** | Fondu | **D** |
  | Borders | Borders | **B** | Bordures | **O** |
  | Seams | Seams | **E** | Raccords | **R** |
  | Grid background | Grid background | **G** | Fond de grille | **G** |
  | Cascade | Cascade | **C** | Cascade | **C** |
  | Layers | Layers | **L** | Calques | **L** |

- **Where the letters live**: one resource entry per tab and language, beside its label (`MainEffectCropKey` = `C`
  / `R`), never an `&` inside the label itself — the labels are read elsewhere (tooltips, preset descriptions),
  where an `&` would show. A new tab gets its letter there.
- **No conflict found**: no Alt + letter is taken in the main window today — `ProcessCmdKey` handles none, no
  control of the main window has an `&` mnemonic (the only one, `PanelPresetDescription`, is in the preset dialog),
  and the app has no menu bar. `SHORTCUTS.md` lists Alt only with the wheel, ↑, ↓, F4 and Space.

---

## Behaviour

- **Handled in `MainForm.ProcessCmdKey`**, before the `switch`: the key's letter, read in the UI language, looked up
  in the toolbar its modifiers name; found, the tab is selected through the same route as a click
  (`TabClicked`), and the key is taken — so Windows does not beep for a mnemonic it cannot find.
- **A focused text field** *(open question 3)*: proposed — the shortcut works there too. Alt + letter types nothing
  in a text field (the Alt + numpad codes are digits, not letters), unlike Ctrl + Z which edits its text.
- **The tab already selected**: pressing its shortcut again does nothing — a click on it does nothing either.
- **The toolbar disabled** *(open question 4)* — the effects toolbar with no cell (nor layer) selected, either
  toolbar while exporting: the mouse cannot select a tab then.
- **Releasing Alt** after Alt + letter starts no menu mode: Windows starts it only for Alt pressed and released
  alone. Alt alone keeps its current behaviour.

---

## Display

How the user learns a tab's shortcut *(open question 5, raised by the user, see Iteration 1)*. Today the label is
drawn with `TextFormatFlags.NoPrefix` (`EffectTabs.PaintTab`): no letter underlined; the tab's tooltip only says
why a checkbox is disabled. Candidates:

- **The letter underlined while Alt is held** — Windows' own convention for menus and buttons (keyboard cues,
  `Control.ShowKeyboardCues`): hidden until Alt is pressed, always shown when Windows' *Underline access keys*
  setting is on. For the Global tabs, the same underline, the tooltip naming the second modifier.
- **KeyTips, as in Office**: a small badge holding the letter over each tab while Alt is held.
- **A tooltip over the tab**: `Crop (Alt+C)` on hover, beside the disabled checkbox's reason.

Proposed: the underline while Alt is held **and** the tooltip on hover.

---

## Shortcuts Window and Docs

- **`SHORTCUTS.md` gets a section `## Effect Tabs`** — one row per tab, cell effects then Global tabs — and
  `SHORTCUTS.fr.md` its French mirror with the **French letters**: each list names the keys of its own language, as
  the shortcuts window shows the list of the UI language (RULES.md § UI Language).
- **RULES.md § Effects Toolbar** gains the rule: every tab has an access key, a letter of its label in each
  language, unique within its toolbar; selecting by key = selecting by click. § Global Toolbar inherits it.
- **GLOSSARY.md / GLOSSARY.fr.md**: *Effect tab* mentions its access key.
- **README**: no list of keys (RULES.md § Keyboard Shortcuts › One place per fact) — unchanged unless it describes
  the tabs' use.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| Every tab of each toolbar has a letter, in English and in French | `tests/ImageGridFusion.Tests/UI/TabAccessKeysTests.cs` | Create |
| Each letter is a letter of its tab's label in that language (case- and accent-insensitive: *Détourage* → D) | `tests/ImageGridFusion.Tests/UI/TabAccessKeysTests.cs` | Create |
| Letters are unique within a toolbar, per language | `tests/ImageGridFusion.Tests/UI/TabAccessKeysTests.cs` | Create |
| A key with its modifiers resolves to the right toolbar and tab; another modifier combination resolves to none | `tests/ImageGridFusion.Tests/UI/TabAccessKeysTests.cs` | Create |
| The underlined character's index in a label (the one drawn underlined) | `tests/ImageGridFusion.Tests/UI/TabAccessKeysTests.cs` | Create — only if the underline is chosen |

---

## Open Questions

- [ ] 1. The Global tabs' modifier: Alt + Shift + letter (proposed), or another?
- [ ] 2. The letters of the table in § Keys — approved as they are, or changed for some tabs?
- [ ] 3. With a text field focused, does the shortcut work (proposed), or does the field keep the keys?
- [ ] 4. With the toolbar disabled (no cell selected, an export running), does the shortcut select the tab anyway —
  the tab belongs to the toolbar, its options showing disabled — or do nothing, like the mouse?
- [ ] 5. How the shortcut is shown: the letter underlined while Alt is held, KeyTips badges, a tooltip on hover, or
  a combination (proposed: underline + tooltip)?

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-20

Initial design from the scoping answers (Q&A 1–4): Alt + letter, selection only, the Global tabs included with a
distinct modifier, one scout pass. The scout pass found no Alt + letter taken in the main window, the tab labels
translated — hence letters per language — and the label drawn without prefix today.

The user asked, while the exploration ran, whether the shortcut would be shown on the tab or in a tooltip near it
when Alt is pressed: logged as open question 5, with the candidates in § Display.

---

## Implementation Log

Which delivery steps are done, and in which iteration. A step that does not apply
says so rather than staying blank.

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| SHORTCUTS.md / SHORTCUTS.fr.md | | | |
| RULES.md | | | |
| GLOSSARY.md / GLOSSARY.fr.md | | | |
| README | | | |

---

## Q&A Log

Questions asked by the agent during design, with user responses.

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Which keys reach an effect tab? | Alt + letter — a mnemonic letter per effect, underlined in the label as in Windows menus | 2026-11-20 |
| 2 | What does a tab's shortcut do? | Selects only, like a click on the tab outside its checkbox | 2026-11-20 |
| 3 | Do the Global toolbar's tabs get shortcuts too? | Yes, the same scheme, with a distinct modifier if the letters overlap | 2026-11-20 |
| 4 | Exploration depth? | Straightforward — a single scout pass | 2026-11-20 |
| 5 | Global tabs' modifier (open question 1) | | |
| 6 | The letters (open question 2) | | |
| 7 | A focused text field (open question 3) | | |
| 8 | The toolbar disabled (open question 4) | | |
| 9 | How the shortcut is shown (open question 5) | | |

---

*Last updated: 2026-11-20*
