# Settings Menu Semantic Grouping

> Working document — the ⚙ menu reorganised by meaning, everything groupable in a submenu.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The ⚙ menu has grown to **36 entries in one flat list** — 31 actions, settings and submenus, 3 greyed
captions, 5 separators — built in one `AddRange` (`UI/MainForm.cs:902`). The user finds it unreadable.

The work regroups it **by meaning**, every groupable set of entries going into a submenu, so the first
level shows a handful of subjects instead of every setting.

Scope agreed at scoping (Q&A 1–4):

- **The ⚙ menu only** — the context menus, Copy ▾ / Save ▾ and the tray's menu are left as they are.
- **Free depth**: as many submenu levels as the meaning calls for.
- **Regroup, reorder and rename**: an entry's label may be shortened once its submenu names its subject
  (*File explorer pages per load* → *Pages per load* under *File explorer*). No entry moves to another
  menu or to a settings window, no setting is added or removed, every behaviour stays.

---

## Current Menu

As built today, top-down (English label — French label):

| # | Entry | Kind |
|---|---|---|
| 1 | Language / Langue | values submenu |
| 2 | Start with Windows — Démarrer avec Windows | toggle |
| 3 | Twitter corners by default — Coins Twitter par défaut | toggle |
| 4 | Video size — Taille des vidéos | values submenu |
| 5 | Guides show from — Guides affichés dès | values submenu |
| 6 | Gap bars from — Barres d'écart depuis | values submenu |
| 7 | File explorer folder… — Dossier de l'explorateur de fichiers… | dialog |
| 8 | Secondary sources… — Sources secondaires… | window |
| 9 | File explorer pages per load — Pages par chargement de l'explorateur | values submenu |
| 10 | Thumbnail steps — Paliers des miniatures | toggles submenu |
| 11 | Thumbnails loaded at once — Miniatures chargées à la fois | values submenu |
| 12 | File explorer groups — Groupes de l'explorateur de fichiers | toggles submenu |
| 13 | GIPHY | submenu (views, key, rating) |
| 14 | X account — Compte X | submenu (sign in / out) |
| — | *separator* | |
| 15 | *File contents* — *Contenu des fichiers* | greyed caption |
| 16 | Search file contents (OCR) — Rechercher dans le contenu des fichiers (OCR) | toggle |
| 17 | Rebuild content index — Reconstruire l'index du contenu | action |
| 18 | OCR result style — Style du résultat OCR | submenu (curved, thickness, color) |
| — | *separator* | |
| 19 | *People* — *Personnes* | greyed caption |
| 20 | Face analysis — Analyse des visages | toggle |
| 21 | Face grouping — Regroupement des visages | values submenu |
| 22 | Forget faces… — Oublier les visages… | destructive action |
| — | *separator* | |
| 23 | *Image content* | greyed caption |
| 24 | Visual analysis — Analyse visuelle | toggle |
| 25 | Similar images — Images similaires | values submenu |
| 26 | Captions — Descriptions | toggle |
| 27 | French search — Recherche en français | toggle |
| 28 | Forget visual analysis… — Oublier l'analyse visuelle… | destructive action |
| — | *separator* | |
| 29 | Memory — Mémoire | submenu (readout, Unload engines) |
| — | *separator* | |
| 30 | Component updates… — Mises à jour des composants… | window |
| 31 | Keyboard shortcuts… (F1) — Raccourcis clavier… | window |
| 32 | Open app folder — Ouvrir le dossier de l'application | action |

What makes it unreadable: entries 1–14 mix the app, the grid and the file explorer with no separator;
the three analysis blocks are told apart by greyed captions only; every entry stays on the first level.

---

## Proposed Menu

*Agreed (Iterations 2–3).* The greyed captions disappear: a submenu's own name
replaces them.

```
⚙
├─ 🌐 Language / Langue ▸                    (values, unchanged, bilingual)
├─ 🚀 Start with Windows                     (toggle)
├─ ───
├─ 🖼 Grid ▸                                  Grille
│    ├─ Twitter corners by default
│    ├─ Video size ▸
│    ├─ Guides show from ▸
│    └─ Gap bars from ▸
├─ 📁 File explorer ▸                         Explorateur de fichiers
│    ├─ Base folder…                          (was File explorer folder…)
│    ├─ Secondary sources…
│    ├─ ───
│    ├─ Groups ▸                              (was File explorer groups)
│    ├─ Pages per load ▸                      (was File explorer pages per load)
│    ├─ Thumbnail steps ▸
│    └─ Thumbnails loaded at once ▸
├─ 🔎 Analysis ▸                              Analyse
│    ├─ 📝 Text (OCR) ▸                       (was the File contents block)
│    │    ├─ Search file contents
│    │    ├─ OCR result style ▸
│    │    └─ Rebuild content index
│    ├─ 👨‍🦰 People ▸
│    │    ├─ Face analysis
│    │    ├─ Face grouping ▸
│    │    ├─ ───
│    │    └─ Forget faces…
│    └─ 🏷 Image content ▸
│         ├─ Visual analysis
│         ├─ Similar images ▸
│         ├─ Captions
│         ├─ French search
│         ├─ ───
│         └─ Forget visual analysis…
├─ 🌍 Online services ▸                       Services en ligne
│    ├─ GIPHY ▸
│    └─ X account ▸
├─ ───
├─ 🧠 Memory ▸
├─ 🧩 Component updates…
├─ ───
├─ ⌨️ Keyboard shortcuts…    F1
└─ 📂 Open app folder
```

- **Icons**: every new submenu gets an icon of `UiIcons` (RULES.md § Icons) — 🖼 Grid (`SettingsGrid`),
  📁 File explorer (`Folder`, taken from the base folder's entry, which gets 🏠 `BaseFolder`), 🔎 Analysis
  (`Analysis`), 📡 Online services (`OnlineServices`); Text (OCR), People and Image content take the emoji
  already meaning their subject (📝, 👨‍🦰, 🏷), shared with their first entry; the entries keep theirs.
- **Resources**: `MainSettingsGrid`, `MainSettingsExplorer`, `MainSettingsAnalysis`, `MainSettingsTextOcr`,
  `MainSettingsOnline` added; `MainSettingsFileContents` (the old caption) removed; `MainSettingsPeople` and
  `MainSettingsImageContent` now name submenus. Renamed: *Base folder…* / *Dossier de base…*, *Groups* /
  *Groupes*, *Pages per load* / *Pages par chargement*, *Search file contents* / *Rechercher dans le contenu
  des fichiers* (the submenu says OCR). The new submenus have no tooltip.
- **Labels**: new texts in `Strings.resx` and `Strings.fr.resx` together (RULES.md § UI Language);
  the tooltips stay, a shortened label's tooltip unchanged.
- **Behaviour unchanged**: every entry keeps its handler, its check state, its enabling and its
  `DropDownOpening` refresh (Memory, GIPHY, X account). A refresh hooked on the ⚙ menu's own `Opening`
  that touches an entry now in a submenu still runs before that entry shows.
- **Opened from elsewhere**: the memory readout's click (its own copy of the Memory entries) and F1 are
  unaffected.

---

## Documentation Impact

The docs name ⚙ menu entries ~23 times in each README, ~21 in each GLOSSARY, ~22 in RULES.md, 2–3 in
SHORTCUTS. Each mention of an entry moved or renamed is updated to its new path — *the ⚙ menu's
**File explorer › Pages per load*** — in the English and French versions in the same commit
(`../CLAUDE.md` § French Versions).

### New Rule — RULES.md § Settings Menu

A new section of RULES.md, after § App Settings:

- The ⚙ menu is **grouped by meaning**: its first level holds Language / Langue, Start with Windows, the
  subject submenus — **Grid**, **File explorer**, **Analysis** (Text (OCR), People, Image content),
  **Online services** — then Memory, Component updates…, Keyboard shortcuts…, Open app folder.
- **A new entry goes into the submenu of its subject**, never on the first level; a subject with no
  submenu yet gets one when it has two entries or more. Inside a submenu, the toggle turning a feature on
  comes first, its settings after it, a destructive action (*Forget…*) last after a separator.
- No greyed caption: a submenu's name says its subject. A label inside a submenu does not repeat it
  (*Pages per load*, not *File explorer pages per load*).

---

## Test Impact

Nothing testable changes: the menu is built in `MainForm`'s constructor, no unit test reads it, and
no behaviour changes. No test created or updated — the check is a manual walk through the menu in both
UI languages.

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| — | — | — |

---

## Open Questions

- [x] ~~The three analysis blocks: one **Analysis** submenu holding Text, People and Image content (draft),
      or **three first-level submenus**?~~ → One **Analysis** submenu
- [x] ~~*Forget faces…* and *Forget visual analysis…*: at the end of their own group after a separator
      (draft), or together in a **Forget / reset data** group?~~ → At the end of their own group, after a separator
- [x] ~~*Memory* and *Component updates…*: kept on the first level (draft), or grouped in an **Engines**
      submenu?~~ → First level
- [x] ~~GIPHY and X account: grouped under **Online services** (draft), or GIPHY under *File explorer*
      (its views live there) and X account left alone?~~ → **Online services**
- [x] ~~*Twitter corners by default* and *Video size*: under **Grid** (draft), or Video size apart, in an
      **Export** group?~~ → Both under **Grid**
- [x] ~~A new rule in RULES.md fixing the groups, so a future setting lands in its group?~~ → Yes, § Settings Menu

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-20

Scope settled at scoping: the ⚙ menu only, free depth, regroup and rename allowed, a straightforward
subject. The current menu inventoried from `UI/MainForm.cs:902` and the resources; a first grouping
drafted — Language and Start with Windows on top, then Grid, File explorer, Analysis (Text, People,
Image content), Online services, then Memory, Component updates, Keyboard shortcuts, Open app folder.

### Iteration 2 — 2026-11-20

The draft confirmed on four points (Q&A 5–8): the three analysis blocks under one **Analysis** submenu;
each *Forget…* entry at the end of its own group after a separator; *Memory* and *Component updates…*
kept on the first level; GIPHY and X account under **Online services**.

### Iteration 3 — 2026-11-20

*Video size* stays under **Grid** with the other composition settings (Q&A 9). A RULES.md § Settings
Menu is added to the plan, fixing the groups and where a new entry goes (Q&A 10). No open question left.

### Iteration 4 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree on `feature/settings-menu-semantic-grouping`.

### Iteration 5 — 2026-11-20 — 🧭 Implementation choices

- **Icons** of the new submenus chosen: 🖼 Grid, 📁 File explorer (the base folder's entry moving to 🏠),
  🔎 Analysis, 📡 Online services; Text (OCR), People and Image content share their first entry's icon.
- **"(OCR)" dropped** from *Search file contents*: its submenu, *Text (OCR)*, says it.
- **The old caption key** `MainSettingsFileContents` removed, replaced by `MainSettingsTextOcr`; `People` and
  `Image content` keep their keys, now submenu names.
- **No tooltip** on the new submenus: their entries keep theirs.
- **Docs**: generic mentions with no entry name were given their submenu where the place was clear
  (glossary rows, the README's Video size); the README's list of what the ⚙ menu holds names the Analysis
  and Online services submenus too. The README and the glossary / shortcuts were updated by two subagents,
  reviewed and committed apart.
- No rule broken.

### Iteration 6 — 2026-11-23 — ⚙️ Post-implementation — Review after the parallel sessions

A review of the ⚙ menu once other sessions had added entries to it (`main` at `615f96a`): File explorer gained
*Thumbnails pass* and *Forget thumbnails…*, Online services *Download history* and *Download folders*, all in their
submenus, the docs free of the old labels. Two gaps, both fixed on the user's yes:

- **RULES.md § Settings Menu** listed Online services as GIPHY and X account only: it now names Download history and
  Download folders too.
- **File explorer's order**: *Thumbnails pass*, a toggle, stood after the thumbnails' settings; it moves before
  *Thumbnail steps*, the toggle first as the rule says.

---

## Implementation Log

Which delivery steps are done, and in which iteration. A step that does not apply
says so rather than staying blank.

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 5 | 2026-11-20 | `MainForm` menu assembly, `UiIcons`, both resource files |
| Unit tests | 5 | 2026-11-20 | None — nothing testable changes (§ Test Impact) |
| README | 5 | 2026-11-20 | `README.md` and `README.fr.md` |
| GLOSSARY | 5 | 2026-11-20 | `GLOSSARY.md` and `GLOSSARY.fr.md` |
| RULES.md | 5 | 2026-11-20 | New § Settings Menu, and the entries' mentions |
| SHORTCUTS | 5 | 2026-11-20 | The Ctrl+F row, in both files |

---

## Q&A Log

Questions asked by the agent during design, with user responses.

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Which menus are reorganised? | The ⚙ menu only | 2026-11-20 |
| 2 | How deep may submenus go? | Free — as deep as the meaning calls for | 2026-11-20 |
| 3 | What freedom on the entries themselves? | Regroup, reorder and rename labels; no entry moved to another menu or a window | 2026-11-20 |
| 4 | Straightforward or tricky subject? | Straightforward — a single scout pass | 2026-11-20 |
| 5 | Analysis blocks: one Analysis submenu or three first-level ones? | One Analysis submenu | 2026-11-20 |
| 6 | Forget entries: in their group, or a Forget group? | At the end of their group, after a separator | 2026-11-20 |
| 7 | Memory and Component updates: first level or an Engines submenu? | First level | 2026-11-20 |
| 8 | GIPHY and X account: Online services, or GIPHY under File explorer? | Online services | 2026-11-20 |
| 9 | Video size: under Grid, or an Export group? | Under Grid | 2026-11-20 |
| 10 | A RULES.md rule fixing the groups? | Yes | 2026-11-20 |

---

*Last updated: 2026-11-23*
