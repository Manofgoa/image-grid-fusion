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

- **Cell effect tabs: Alt + letter.** **Global tabs: Alt + Shift + letter** — a distinct modifier is needed:
  with 20 tabs, a single set of letters cannot stay inside every label (in English, every letter of *Format* is
  already taken by a cell effect).
  - **Ctrl + Alt is ruled out**: on an AZERTY keyboard it is AltGr, which types characters (AltGr + E → €) in a
    text field.
  - Alt + Shift alone switches the input language when Windows is set so; Alt + Shift + a letter does not.
- **The letter belongs to the label, in the UI language**: the labels are translated (*Crop* / *Recadrage*), so each
  language has its own letters, each one a letter of the label shown. A letter is unique within its toolbar, in
  each language. The letters:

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
  | *Global, with Alt + Shift* | | | | |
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
  where an `&` would show. A new tab gets its letter there. They are read through `UI/TabAccessKeys`.
- **No conflict found**: no Alt + letter is taken in the main window today — `ProcessCmdKey` handles none, no
  control of the main window has an `&` mnemonic (the only one, `PanelPresetDescription`, is in the preset dialog),
  and the app has no menu bar. `SHORTCUTS.md` lists Alt only with the wheel, ↑, ↓, F4 and Space.

---

## Behaviour

- **Handled in `MainForm.ProcessCmdKey`**, before the `switch`: the key's letter, read in the UI language, looked up
  in the toolbar its modifiers name; found, the tab is selected through the same route as a click
  (`TabClicked`), and the key is taken — so Windows does not beep for a mnemonic it cannot find.
- **A focused text field keeps nothing**: the shortcut works there too. Alt + letter types nothing in a text field
  (the Alt + numpad codes are digits, not letters), unlike Ctrl + Z which edits its text.
- **The tab already selected**: pressing its shortcut again does nothing — a click on it does nothing either.
- **The toolbar disabled — nothing, like the mouse**: the effects toolbar with no cell (nor layer) selected, either
  toolbar while exporting — the shortcut selects no tab, as a click cannot. The key is still taken, so Windows does
  not beep.
- **Releasing Alt** after Alt + letter starts no menu mode: Windows starts it only for Alt pressed and released
  alone. Alt alone keeps its current behaviour.

---

## Display

How the user learns a tab's shortcut (raised by the user, see Iteration 1). Today the label is drawn with
`TextFormatFlags.NoPrefix` (`EffectTabs.PaintTab`): no letter underlined; the tab's tooltip only says why a checkbox
is disabled. Two ways, together:

- **The letter underlined while Alt is held** — Windows' own convention for menus and buttons (keyboard cues,
  `Control.ShowKeyboardCues`): hidden until Alt is pressed, always shown when Windows' *Underline access keys*
  setting is on. The **first occurrence** of the letter in the label, case- and accent-insensitive, is the one
  underlined (*Rotation* → its **o**, *Détourage* → its **D**). The Global tabs are underlined the same way, Alt alone
  showing them too.
- **A tooltip over the tab**, its shortcut in it: `Crop (Alt+C)`, `Fade (Alt+Shift+D)` — on hover anywhere over
  the tab, the checkbox included; over a disabled checkbox, its reason first, the shortcut after it on a line of its
  own. The key names stay as they are in both languages (RULES.md § UI Language), the letter the UI language's
(`Recadrage (Alt+R)`).

Not kept: KeyTips badges, as in Office.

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
| The underlined character's index in a label: the first occurrence of the letter, case- and accent-insensitive (*Rotation* / O → 1, *Détourage* / D → 0) | `tests/ImageGridFusion.Tests/UI/TabAccessKeysTests.cs` | Create |
| The tooltip's shortcut text: `Alt+C` for a cell effect, `Alt+Shift+D` for a Global tab | `tests/ImageGridFusion.Tests/UI/TabAccessKeysTests.cs` | Create |

---

## Open Questions

- [x] ~~1. The Global tabs' modifier: Alt + Shift + letter (proposed), or another?~~ → Alt + Shift + letter
- [x] ~~2. The letters of the table in § Keys — approved as they are, or changed for some tabs?~~ → Approved as they are
- [x] ~~3. With a text field focused, does the shortcut work (proposed), or does the field keep the keys?~~ → It works
  everywhere, text fields included
- [x] ~~4. With the toolbar disabled (no cell selected, an export running), does the shortcut select the tab anyway,
  or do nothing, like the mouse?~~ → Nothing, like the mouse
- [x] ~~5. How the shortcut is shown: the letter underlined while Alt is held, KeyTips badges, a tooltip on hover, or
  a combination?~~ → The letter underlined while Alt is held, and a tooltip on hover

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

### Iteration 2 — 2026-11-20

The five open questions answered (Q&A 5–9), every one as proposed: Alt + Shift for the Global tabs, the letters of
the table, the shortcut working in a text field too, nothing while the toolbar is disabled, the letter underlined
while Alt is held plus a tooltip on hover. § Keys, § Behaviour and § Display updated; § Display now states which
occurrence is underlined and how the tooltip combines with a disabled checkbox's reason; two test rows added.

### Iteration 3 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree (`.claude/worktrees/effect-tab-shortcuts`, branch
`feature/effect-tab-shortcuts`).

### Iteration 4 — 2026-11-20 — 🧭 Implementation choices

No rule broken. Choices the frozen design did not state:

- **`UI/TabAccessKeys`** holds the letters (read from `Strings.Main…Key`), the key resolution (`CellEffectFor` /
  `GlobalEffectFor`: exactly Alt, or exactly Alt + Shift, and a letter A to Z), the underline's index
  (`UnderlineIndex`, the label folded by Unicode decomposition) and the tooltip's shortcut text (`Shortcut`).
- **`EffectTabs`** takes an optional `access` function — a tab's letter and its shortcut text — so the class stays
  generic; it underlines through `TextRenderer`'s `&` prefix (`TabAccessKeys.WithPrefix`, the label's own `&`
  doubled) while `ShowKeyboardCues`, and repaints on `OnChangeUICues`.
- **The tooltip's text** is a resource of its own, `MainEffectShortcutTip` (`{0} ({1})`), in both files.
- **`MainForm.SelectTabByKey`** runs right after F1 in `ProcessCmdKey`, before the text-field whitelist, so a text
  field never keeps the key.
- **`SHORTCUTS.md` / `.fr.md`** got their `## Effect Tabs` / `## Onglets d'effets` section right after *Anywhere*,
  with a paragraph under the table; they are committed **with the code**, as RULES.md § Keyboard Shortcuts requires,
  rather than in the documentation commit.
- **README** unchanged: it lists no keys (RULES.md § Keyboard Shortcuts › One place per fact).

---

## Implementation Log

Which delivery steps are done, and in which iteration. A step that does not apply
says so rather than staying blank.

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 3 | 2026-11-20 | `TabAccessKeys`, `EffectTabs`, `MainForm`, both resource files |
| Unit tests | 3 | 2026-11-20 | `TabAccessKeysTests`, 9 passing |
| SHORTCUTS.md / SHORTCUTS.fr.md | 3 | 2026-11-20 | Committed with the code |
| RULES.md | 3 | 2026-11-20 | § Effects Toolbar |
| GLOSSARY.md / GLOSSARY.fr.md | 3 | 2026-11-20 | *Effect tab* |
| README | 3 | 2026-11-20 | Not applicable — lists no keys |

---

## Q&A Log

Questions asked by the agent during design, with user responses.

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Which keys reach an effect tab? | Alt + letter — a mnemonic letter per effect, underlined in the label as in Windows menus | 2026-11-20 |
| 2 | What does a tab's shortcut do? | Selects only, like a click on the tab outside its checkbox | 2026-11-20 |
| 3 | Do the Global toolbar's tabs get shortcuts too? | Yes, the same scheme, with a distinct modifier if the letters overlap | 2026-11-20 |
| 4 | Exploration depth? | Straightforward — a single scout pass | 2026-11-20 |
| 5 | Global tabs' modifier (open question 1) | Alt + Shift | 2026-11-20 |
| 6 | The letters (open question 2) | As proposed | 2026-11-20 |
| 7 | A focused text field (open question 3) | The shortcut works everywhere | 2026-11-20 |
| 8 | The toolbar disabled (open question 4) | Nothing, like the mouse | 2026-11-20 |
| 9 | How the shortcut is shown (open question 5) | Underlined while Alt is held + tooltip on hover | 2026-11-20 |

---

*Last updated: 2026-11-20*
