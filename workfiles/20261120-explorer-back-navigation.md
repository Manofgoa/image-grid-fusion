# Explorer Back Navigation

> Working document — a history of the places the file explorer showed, walked back and forward like a
> browser's: the mouse's Back / Forward buttons, Backspace, Alt+← / Alt+→.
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

Agreed at scoping (Q&A 1–4):

- **Back means the place shown before**, as in a browser or Windows' Explorer, with **Forward** to walk
  it again. **Alt+↑ stays the parent folder.**
- **Every move of the explorer is a step of its history**: a folder opened (a secondary source's
  included), another view picked, a People group opened or closed, a search, *Similar to …*, a GIPHY list.
- **The mouse's Back button works anywhere in the window**, not over the explorer alone — the grid has no
  other use for it.
- The subject is expected to be straightforward: one scouting pass.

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

The mouse's side buttons: nothing handles `WM_XBUTTONUP` nor `WM_APPCOMMAND`. Windows turns an
unhandled X-button release into `WM_APPCOMMAND` (`APPCOMMAND_BROWSER_BACKWARD` / `FORWARD`), which
bubbles up to the top-level window — `MainForm.WndProc` (`MainForm.cs:1892`) already overrides it. The same
command comes from a keyboard's Back / Forward media keys.

---

## History

*(To complete once the Open Questions are answered.)*

- **A place** (`ExplorerPlace`, an immutable record): the view, the open folder and the source it is in,
  the People group open, the search box's text, the *Similar to* source, the GIPHY kind and query — and
  the tile selected when it was left, to select it again.
- **One history** of places, held by the explorer, a cursor in it: a move pushes the new place and drops
  what Forward could reach; Back and Forward move the cursor and **show the place** without pushing.
- **One route to show a place** (`ShowPlace`), through the existing routes (`SetMode`, `Navigate`,
  `OpenSource` / `LeaveSource`, `OpenGroup`, `ShowSimilar`, the search box), flagged so they push nothing.
- Pure logic (the list, the cursor, push, back, forward, cap) in a class of its own,
  `Explorer/ExplorerHistory`, unit-tested apart from the panel.

## Inputs

| Input | Where | Does |
|---|---|---|
| Mouse Back / Forward (XButton1 / XButton2) | Anywhere in the main window | Back / Forward |
| Back / Forward media keys | Anywhere in the main window | Back / Forward (the same `WM_APPCOMMAND`) |
| <kbd>Backspace</kbd> | The tiles focused | **Back** — today the parent folder |
| <kbd>Alt</kbd>+<kbd>←</kbd> / <kbd>Alt</kbd>+<kbd>→</kbd> | *(Open Question)* | Back / Forward |
| <kbd>Alt</kbd>+<kbd>↑</kbd>, the breadcrumb's ↑ | Unchanged | The parent folder — a move, so a step of the history |

Backspace in the search box keeps deleting a character.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| Push after Back drops the forward steps | `tests/ImageGridFusion.Tests/Explorer/ExplorerHistoryTests.cs` | Create |
| Back / Forward at the ends do nothing, say so (`CanGoBack` / `CanGoForward`) | same | Create |
| Pushing the place already current adds no step | same | Create |
| The cap drops the oldest steps | same | Create |
| *(rows for the answers to the Open Questions)* | | |

The panel's wiring (the keys, `WM_APPCOMMAND`, `ShowPlace`) is UI: checked by hand at the delivery launch.

---

## Open Questions

- [ ] A search typed live: when does it become a step — when the typing pauses, or only once the place is left (its text kept in the place, updated while typing)?
- [ ] Back to a GIPHY list other than the last one kept per kind: show it again from a kept copy (memory), call the API again (budget), or skip it?
- [ ] Where do Alt+← / Alt+→ work: the explorer focused only, or anywhere in the window (a text field aside)?
- [ ] Should the breadcrumb get ← / → buttons beside its ↑, greyed when there is nothing to go to?
- [ ] The mouse's Back button with the explorer collapsed: open it and go back, or do nothing?
- [ ] Is the history kept between sessions, or empty at each launch?
- [ ] What a place gives back: the tile selected only, or also the list's scroll position?
- [ ] The history's cap (e.g. 50 places)?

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

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| SHORTCUTS.md / SHORTCUTS.fr.md | | | |
| README | | | |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | What does "back" do (the key and the mouse button)? | The place shown before, as a browser — with Forward (mouse button 5, Alt+→); Alt+↑ stays the parent folder | 2026-11-20 |
| 2 | Which moves does the history keep? | Folders, view changes, People groups, searches (a search, *Similar to*, a GIPHY list) | 2026-11-20 |
| 3 | Where does the mouse's Back button work? | Anywhere in the window | 2026-11-20 |
| 4 | Straightforward or tricky subject? | Straightforward | 2026-11-20 |
| 5 | When does a search typed become a step? | | |
| 6 | Back to an older GIPHY list? | | |
| 7 | Where do Alt+← / Alt+→ work? | | |
| 8 | ← / → buttons in the breadcrumb? | | |
| 9 | The mouse's Back with the explorer collapsed? | | |
| 10 | History kept between sessions? | | |
| 11 | What a place gives back (selection, scroll)? | | |
| 12 | The history's cap? | | |

---

*Last updated: 2026-11-20*
