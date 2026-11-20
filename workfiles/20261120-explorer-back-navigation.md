# Explorer Back Navigation

> Working document — a history of the places the file explorer showed, walked back and forward like a
> browser's: the mouse's Back / Forward buttons, Backspace, Alt+← / Alt+→, the breadcrumb's ← / →.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The file explorer moves between many places — folders, secondary sources, views, a People group, a
search, *Similar to …*, a GIPHY list — but only goes **up**: the breadcrumb's ↑, and Backspace or
Alt+↑ on the tiles, give the parent folder (`FileExplorerPanel.GoUp`; in a GIPHY view, the trending; in
the People view, the groups). Nothing brings back **the place shown before**, and the mouse's side
buttons do nothing.

The user's request (2026-11-20): *Explorateur : retour arrière — clic bouton retour souris, touche retour
arrière.*

Agreed (Q&A 1–12):

- **Back means the place shown before**, as in a browser or Windows' Explorer, with **Forward** to walk
  it again. **Alt+↑ stays the parent folder.**
- **Every move of the explorer is a step of its history**: a folder opened (a secondary source's
  included), another view picked, a People group opened or closed, a search, *Similar to …*, a GIPHY list.
- **The mouse's Back / Forward buttons and Alt+← / Alt+→ work anywhere in the window**; the breadcrumb
  gets **← / →** buttons beside its ↑.
- With the explorer **collapsed**, nothing happens.
- **Not persisted**: empty at each launch, **50 places** at most.
- Going back gives the place **as it was left**: its tile selected and its list scrolled where it stood.

No row of `TODO-FEATURES.md` matches the request.

---

## Today's Navigation (codebase)

| Move | Code | Notes |
|---|---|---|
| A folder opened, a breadcrumb segment, ↑ | `FileExplorerPanel.Navigate(relative, select)` | Sets `_openFolder`, empties the search box, selects the folder just left; raises `FolderViewChanged` (the open folder is remembered between sessions) |
| A secondary source entered / left | `OpenSource` / `LeaveSource` → `SetOpenSource` + `Navigate` | Leaving a source pauses its run |
| Another view | `ChangeMode` (user) → `SetMode` | Resets `_openGroup` and `_similarTo`; drops a GIPHY call in flight |
| A People group opened / closed | `OpenGroup(id)` | Empties the search box |
| *Similar to …* | `ShowSimilar` (`FileExplorerPanel.Vision.cs`) | The search view (`ExplorerMode.Favorites`), box emptied, `_similarTo` set |
| A search typed | the search box, live | No commit point: results follow the typing |
| A GIPHY search / the trending | `SearchGiphy` / `ShowGiphyTrending` | **One API call each** (budget: 100 an hour). `_giphyKept` keeps **the last list per kind** only |
| Backspace, Alt+↑ on the tiles | `ThumbnailGrid` (`UpRequested`) → `GoUp` | `ThumbnailGrid.cs:579-590` |
| Alt+↑ in the search box | `OnSearchKeyDown` → `GoUp` | |
| The list's scroll | `ThumbnailGrid.AutoScrollPosition`; tiles loaded a load at a time (`ShowLoaded`) | |

The mouse's side buttons: nothing handles `WM_XBUTTONUP` nor `WM_APPCOMMAND`. Windows turns an
unhandled X-button release into `WM_APPCOMMAND` (`APPCOMMAND_BROWSER_BACKWARD` / `FORWARD`), which
bubbles up to the top-level window — `MainForm.WndProc` (`MainForm.cs:1892`) already overrides it. The same
command comes from a keyboard's Back / Forward media keys.

---

## History

- **A place** (`ExplorerPlace`, an immutable record): the view, the open folder and the source it is in,
  the People group open, the search box's text, the *Similar to* source, the GIPHY kind with its list
  (below) — and, **when it is left**, the tile selected, the tiles loaded and the list's scroll position.
- **One history** of places, held by the explorer, a cursor in it: a move pushes the new place and drops
  what Forward could reach; Back and Forward move the cursor and **show the place** without pushing.
  Pushing a place equal to the current one adds no step. **50 places** at most, the oldest dropped first.
  Empty at each launch, its first place the one the explorer opens on; never written to disk.
- **A search typed is no step by itself**: the current place's search text follows the box while typing
  (the place updated in place); the step is made by the next move, which leaves the place with its text.
  Going back to it puts the text back in the box, and the search runs again (local, free).
- **A GIPHY list is kept with its place**: its rows, whether more pages remain and its query, for the
  session — so Back and Forward show it **without an API call** (§ Online Libraries: nothing calls the
  API but a user's request). A place dropped from the history drops its list. A new key or a new rating
  — which forget the kept lists today — drop them from the history too: such a place shows the view's
  invitation, its query in the box — as does a GIPHY place left before its call answered.
- **One route to show a place** (`ShowPlace`), through the existing routes (`SetMode`, `Navigate`,
  `OpenSource` / `LeaveSource`, `OpenGroup`, `ShowSimilar`, the search box), flagged so they push nothing;
  then the selection and the scroll put back — enough tiles loaded first for the scroll to reach them.
  A place that no longer exists — a folder gone, a group gone, a source removed — gives its nearest
  existing one, as the open folder already does.
- Pure logic (the list, the cursor, push, update in place, back, forward, cap) in a class of its own,
  `Explorer/ExplorerHistory`, unit-tested apart from the panel.

## Inputs

| Input | Where | Does |
|---|---|---|
| Mouse Back / Forward (XButton1 / XButton2) | Anywhere in the main window, through `WM_APPCOMMAND` in `MainForm.WndProc` | Back / Forward |
| Back / Forward media keys | Same | Back / Forward |
| <kbd>Alt</kbd>+<kbd>←</kbd> / <kbd>Alt</kbd>+<kbd>→</kbd> | Anywhere in the main window (`MainForm.ProcessCmdKey`), a text field of the grid's options keeping its keys | Back / Forward |
| <kbd>Backspace</kbd> | The tiles focused | **Back** — today the parent folder |
| The breadcrumb's **←** / **→** | Before its ↑, greyed when there is nothing to go to — where the breadcrumb shows: the folder, People and GIPHY views (the search view's caption line is a label, without them) | Back / Forward |
| <kbd>Alt</kbd>+<kbd>↑</kbd>, the breadcrumb's ↑ | Unchanged | The parent folder — a move, so a step of the history |

- Backspace in the search box keeps deleting a character.
- With the **explorer collapsed**, none of them does anything.
- `SHORTCUTS.md` and `SHORTCUTS.fr.md` change in the same commit as the keys (RULES.md § Keyboard
  Shortcuts): the File Explorer section's Backspace row, new rows for Alt+← / Alt+→ and the mouse's
  buttons in the *Anywhere* section.
- The ← / → buttons' tooltips are new texts, in both resource files (RULES.md § UI Language).

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| Push after Back drops the forward steps | `tests/ImageGridFusion.Tests/Explorer/ExplorerHistoryTests.cs` | Create |
| Back / Forward at the ends do nothing, say so (`CanGoBack` / `CanGoForward`) | same | Create |
| Pushing the place already current adds no step | same | Create |
| The cap keeps 50 places, the oldest dropped first | same | Create |
| Updating the current place (the search text) adds no step, and Back then Forward gives the updated place | same | Create |
| Leaving a place keeps its selection and scroll, given back by Back | same | Create |

The panel's wiring (the keys, `WM_APPCOMMAND`, the breadcrumb buttons, `ShowPlace`) is UI: checked by
hand at the delivery launch.

---

## Open Questions

- [x] ~~A search typed live: when does it become a step?~~ → Once the place is left: its text kept in the place, updated while typing; typing adds no step
- [x] ~~Back to a GIPHY list other than the last one kept per kind?~~ → Each list kept with its place for the session, shown again without an API call
- [x] ~~Where do Alt+← / Alt+→ work?~~ → Anywhere in the window, a text field aside
- [x] ~~← / → buttons in the breadcrumb?~~ → Yes, before its ↑, greyed when there is nothing to go to
- [x] ~~The mouse's Back button with the explorer collapsed?~~ → Nothing happens
- [x] ~~History kept between sessions?~~ → No: empty at each launch
- [x] ~~What a place gives back?~~ → Its selected tile and its scroll position
- [x] ~~The history's cap?~~ → 50 places

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-20

Scoping answered (Q&A 1–4): browser-like history with Forward, every move a step, the mouse's Back
button anywhere in the window, Alt+↑ kept as the parent folder. Codebase scouted: the moves' routes, the
`WM_APPCOMMAND` route through `MainForm.WndProc`, the GIPHY budget constraint. First shape of the history
(`ExplorerPlace`, `ExplorerHistory`, `ShowPlace`); eight questions left open.

### Iteration 2 — 2026-11-20

The eight questions answered (Q&A 5–12): a search typed updates its place, the step made by the next
move; GIPHY lists kept with their places, no API call on Back; Alt+← / Alt+→ anywhere; ← / → buttons in
the breadcrumb; nothing while collapsed; not persisted, 50 places; selection and scroll given back.
§ History and § Inputs completed, the Test Impact rows added. Derived from them, open to the user's
reading: a place gone gives its nearest existing one; a new GIPHY key or rating drops the kept lists
from the history.

### Iteration 3 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree on `feature/explorer-back-navigation`.

### Iteration 4 — 2026-11-20 — 🧭 Implementation choices

- **Recording at one place**: `ShowLoaded`, which every list goes through, keeps the place it replaces (selection,
  tiles loaded, scroll) and posts the record of the new one; the lists of one route make one step (`PostPlace`, a
  `BeginInvoke`). No route records its own step.
- **Restoring through the existing routes** (`SetMode`, `SetOpenSource` + the open folder, `OpenGroup`, the similar
  images, `ShowGiphyRows`), the place being restored replacing the history's entry once its list shows, then its
  selection and scroll put back (`PutBack`).
- **The ← / → buttons live in the breadcrumb only**: the search view shows a caption label instead, so they are not
  there; the keys and the mouse's buttons work in every view.
- **A GIPHY place left before its call answered** comes back as the view's invitation, its query in the box — no call.
- **The breadcrumb's ↑ tooltip** no longer names Backspace.
- **`SHORTCUTS.md` / `.fr.md`** were folded into the two code commits changing the keys (RULES.md § Keyboard
  Shortcuts); the README and glossary in a docs commit, and a new **RULES.md § Explorer History**, not in the design.
- **The keyboard's Back / Forward media keys** do what the mouse's buttons do: the same `WM_APPCOMMAND`.
- Alt+← / Alt+→ are taken even when there is nothing to go to, so they never reach another control.
- No rule broken.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 4 | 2026-11-20 | `ExplorerHistory`, `FileExplorerPanel.History.cs`, the breadcrumb's ← / →, Backspace on the tiles, `MainForm` (`WM_APPCOMMAND`, Alt+← / Alt+→) |
| Unit tests | 4 | 2026-11-20 | `ExplorerHistoryTests`, 8 tests, passing |
| SHORTCUTS.md / SHORTCUTS.fr.md | 4 | 2026-11-20 | With the code commits |
| README | 4 | 2026-11-20 | README, glossary (both languages), RULES.md § Explorer History |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | What does "back" do (the key and the mouse button)? | The place shown before, as a browser — with Forward (mouse button 5, Alt+→); Alt+↑ stays the parent folder | 2026-11-20 |
| 2 | Which moves does the history keep? | Folders, view changes, People groups, searches (a search, *Similar to*, a GIPHY list) | 2026-11-20 |
| 3 | Where does the mouse's Back button work? | Anywhere in the window | 2026-11-20 |
| 4 | Straightforward or tricky subject? | Straightforward | 2026-11-20 |
| 5 | When does a search typed become a step? | Once the place is left: its text kept with the place, typing adds no step | 2026-11-20 |
| 6 | Back to an older GIPHY list? | Each list kept with its place for the session, no new call | 2026-11-20 |
| 7 | Where do Alt+← / Alt+→ work? | Anywhere, a text field aside | 2026-11-20 |
| 8 | ← / → buttons in the breadcrumb? | Yes, greyed when there is nothing to go to | 2026-11-20 |
| 9 | The mouse's Back with the explorer collapsed? | Nothing happens | 2026-11-20 |
| 10 | History kept between sessions? | No, empty at each launch | 2026-11-20 |
| 11 | What a place gives back (selection, scroll)? | The selected tile and the scroll position | 2026-11-20 |
| 12 | The history's cap? | 50 places | 2026-11-20 |

---

*Last updated: 2026-11-20*
