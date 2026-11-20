# Download History

> Working document — the URL zone remembers its previous loads, each with its thumbnail, in a view of the
> file explorer.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

Today the URL zone (*Content download*, RULES.md § Content From a URL) shows one media at a time and remembers
nothing: its URL and its preview are not persisted, and the files it downloads into
`%TEMP%\ImageGridFusion\url-downloads\` are deleted at the next start-up (`UrlDownloads.Clean`).

The request (user, 2026-11-20): **remember the previous loads with their thumbnail**, kept **like the index** — next
to the exe, between sessions — **even once the downloaded file is deleted**, since the media can be downloaded
again from its URL. **1000 entries by default**, the limit an app setting: **None, 100, 500, 1000, 10000**.

Components concerned:

- `UI/UrlZone.cs` — `RunAsync` is where a load succeeds (`ShowReady`): the place an entry is recorded.
- `Web/UrlDownloads.cs`, `Web/UrlLoadResult.cs` — the downloaded file, its rating, the X account.
- `Explorer/ExplorerMode.cs`, `UI/FileExplorerPanel.cs` (`Mode`, `IsOffered`, `NextMode`, the views drop-down),
  `Explorer/ViewCycle.cs` — the views; the GIPHY views (`UI/FileExplorerPanel.Giphy.cs`) are the closest model of a
  view whose rows are not files of the index.
- `UI/ThumbnailGrid.cs` (`ExplorerRow`), `UI/ThumbnailCache.cs` — the tiles and their pictures.
- `UI/AppSettings.cs` — the limit.

---

## Scope (agreed 2026-11-20)

- **URL zone only**: every media the URL zone loads successfully is recorded. The GIPHY downloads are not — they have
  their own kept lists and their hearts.
- **Shown in a view of the file explorer** of its own, beside the folder, search, People and GIPHY views — its tiles,
  their thumbnails, the drag into a cell, the explorer history (← / →) and *Save…* coming from the view machinery
  rather than a new control.
- **A file gone** — deleted from the temp folder, or by the start-up cleaning — is never downloaded again by itself: a
  click or a drag of its tile **puts its URL back into the URL zone's field**; the user clicks **Load**.

---

## The Download History

### An Entry

What a successful load records, **one entry per URL**: loading a URL already there refreshes its entry — every field,
its thumbnail — and moves it to the top.

| Field | From |
|---|---|
| URL | The address typed, as `UrlResolver.Parse` normalised it |
| File path | `UrlLoadResult.Path` — may be gone later |
| Name | The file's name without its extension, as the caption shows it |
| Date | When the load ended — refreshed when the same URL is loaded again |
| Size, dimensions, duration | The caption's facts (`UrlZone.MediaFacts`, the file's length) — each when known |
| Rating, X account | `UrlLoadResult.Rating`, `WithAccount` — the origin line's facts |
| Video or still | `VideoFrames.IsVideoFile(path)`, for the tile's badge |
| Thumbnail | The media's picture, **256 px on its longer side**, written beside the history (§ Storage) |

### Storage

"Like the index": in the `index\` folder next to the exe (`FileIndex.FolderName`), never in the temp folder.

- **The list**: one file, `index\download-history.json` (its name in one constant, `DownloadHistory.FileName`) — the
  newest entry first.
- **The thumbnails**: one file per entry in `index\download-history\` (kebab-case, `DownloadHistory.FolderName`),
  named by the URL's tag (`UrlDownloads.Tag`) — a JPEG (quality 85), a PNG when it holds transparency; an entry dropped
  deletes its thumbnail. Decoded once for the tiles, the cache starting over past 600 pictures and released while the
  window is hidden.
- **Written by the normal instance only**: a `--new-instance` reads the history and shows it, but its loads, its
  removals and its limit changes write nothing into it (RULES.md § Single Instance — the agents' test launches leave
  the user's history alone). **Its loads are kept in memory** for its session — the entry at the top of the view, its
  thumbnail held as a bitmap — so a test launch shows what it loaded; gone when it closes.
- **Loaded at start-up** off the UI thread; an **unreadable list** follows `../CLAUDE.md` § Config Files — renamed to
  `.bak`, an empty history in its place, the status line saying so. A thumbnail missing shows the tile's generic
  picture.

### The Limit

An app setting (`AppSettings.DownloadHistoryLimit`), in a ⚙ menu submenu **Download history** whose values are
**None, 100, 500, 1000** (the default), **10000** — like the *Video size* submenu.

- A new entry past the limit drops the oldest ones, their thumbnails deleted.
- **Lowered**, the entries past the new limit go **at once**, their thumbnails with them, after a confirmation saying
  how many; a limit raised or kept asks nothing.
- **None** records nothing and **empties the history**, after the same confirmation; the Downloads view is then out of
  the views drop-down and the Ctrl+F cycle (`IsOffered`).

### The Files

The start-up cleaning of `url-downloads\` (`UrlDownloads.Clean`) is **unchanged**: a downloaded file lives one session.
Across sessions the history keeps the URL and the thumbnail; its tile shows the file as gone (§ The Downloads View).

---

## The Downloads View

A sixth view of the file explorer, `ExplorerMode.Downloads`, its entry **Downloads** / **Téléchargements** in the
views drop-down after its icon (🕘, `UiIcons.DownloadHistory`, also the ⚙ submenu's), in the Ctrl+F cycle, last. Its
  caption line is the search view's (`Downloads (12)`), not a breadcrumb.

- **Its tiles**: one per entry, the newest first, its thumbnail stretched into the tile like any tile's, its name
  below; a video's badge as the file tiles show it. A row of the history is an `ExplorerRow` of a new kind — its
  `FullPath` the downloaded file's path, its picture the stored thumbnail, never asked from the Shell.
- **Its tooltip**: the URL, then the caption's details and the origin line's (rating, X account), then the date.
- **A file still there**: dragged into a cell, the file arrives as from the URL zone (`DataFormats.FileDrop`); a
  double-click adds it; its menu holds **Save…** (RULES.md § Save Dialogs — a downloaded content).
- **A file gone**: its tile faded, as an unavailable source's (`ExplorerRow.Unavailable`), its tooltip saying so; a
  click, a double-click or a drag puts its URL into the URL zone's field and focuses it (`UrlZone.ShowUrl`), the zone's
  caption inviting to click **Load**; its menu holds Save… greyed and Remove from history only.
- **No heart** on a download tile: its file is a temporary one.
- **The search box filters it** locally, as the user types — every query word in the entry's name or URL, folded as
  the search folds them (`FileSearch`), ranked by `FileSearch.LevelOf` (whole words first, RULES.md § Search Word
  Levels), the newest first within a level; an empty box lists the whole history. Never a network call.
- **Removing by hand**: **Remove from history** in a tile's menu — a submenu whose single item does it, as every
  decision taking something away (RULES.md § People) —, and **Clear history…** in the ⚙ menu's **Download history**
  submenu, after a confirmation saying how many entries go. Neither touches a downloaded file still there.
- **Out of the undo history**, like the rest of the file explorer; a place of the explorer history like the others
  (RULES.md § Explorer History — covered by `ShowLoaded`).

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| An entry recorded is first; the oldest dropped past the limit, its thumbnail with it | `tests/ImageGridFusion.Tests/Web/DownloadHistoryTests.cs` | Create |
| The list written then read back gives the same entries, every field | `tests/ImageGridFusion.Tests/Web/DownloadHistoryTests.cs` | Create |
| An unreadable list is renamed `.bak` and gives an empty history | `tests/ImageGridFusion.Tests/Web/DownloadHistoryTests.cs` | Create |
| The limit's values and default read from the settings, a foreign value giving 1000 (`DownloadHistory.LimitOf`) | `tests/ImageGridFusion.Tests/Web/DownloadHistoryTests.cs` | Create |
| The search's filter: name and URL words, whole words first, newest first within a level | `tests/ImageGridFusion.Tests/Web/DownloadHistoryTests.cs` | Create |
| `Remove` and `Clear` drop the entries and their thumbnails; a read-only history (`--new-instance`) writes nothing | `tests/ImageGridFusion.Tests/Web/DownloadHistoryTests.cs` | Create |
| A read-only history keeps its loads in memory, their thumbnails with them, and writes nothing | `tests/ImageGridFusion.Tests/Web/DownloadHistoryTests.cs` | Update |
| The Downloads view in the Ctrl+F cycle, left out while not offered | `tests/ImageGridFusion.Tests/Explorer/ViewCycleTests.cs` | Update |

---

## Open Questions

- [x] ~~The temp folder is emptied at every start-up: keep it so, or keep the files the history still holds?~~ → Kept
  so: the history is URLs and thumbnails across sessions, a file lives one session
- [x] ~~The thumbnail's stored size?~~ → 256 px on its longer side
- [x] ~~The same URL loaded again?~~ → One entry, refreshed and moved to the top
- [x] ~~Lowering the limit, or choosing **None**: when do the entries past it go?~~ → At once, after a confirmation
  saying how many; None empties the history
- [x] ~~Does the search box filter the Downloads view?~~ → Yes, locally by name and URL, whole words first
- [x] ~~Removing entries by hand?~~ → Both: **Remove from history** on a tile, **Clear history…** in the submenu
- [x] ~~Does a `--new-instance` record its loads?~~ → No: it reads the history, writes nothing into it

---

## Design Iterations

### Iteration 1 — 2026-11-20

Initial design from the request and the scoping answers: a Downloads view of the file explorer over a history kept in
`index\` (a JSON list and a thumbnails folder), recording the URL zone's successful loads only, its limit a ⚙ menu
submenu (None, 100, 500, 1000 by default, 10000); a tile whose file is gone puts its URL back into the URL zone's field.
Seven questions left open.

### Iteration 2 — 2026-11-20

The seven questions answered (Q&A 5–11): the start-up cleaning unchanged, a file living one session; 256 px
thumbnails; one entry per URL, refreshed and moved up; a lowered limit or None drops entries at once after a
confirmation, None also leaving the view out; the search box filters the view by name and URL; Remove from history and
Clear history…, both confirmed; a `--new-instance` writes nothing into the history.

### Iteration 3 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree on `feature/download-history`.

### Iteration 4 — 2026-11-20 — 🧭 Implementation choices

No project rule broken. Choices the frozen design left open:

- **Icon**: 🕘 (`UiIcons.DownloadHistory`) for the view and the ⚙ submenu, rather than the Load button's ⬇️ — one icon
  per action (RULES.md § Icons): Load downloads, the view shows a history. ➖ for Remove from history, 🧹 for Clear
  history….
- **Caption, not breadcrumb**: the view shows the search view's caption line (`Downloads (12)`, the results' count while
  filtering), so its ← / → buttons do not show there; Alt+← / Alt+→ and the mouse's buttons still walk the explorer
  history.
- **Thumbnail format**: JPEG at quality 85, PNG when the picture holds transparency (a sticker, a cut-out PNG) — 256 px
  as agreed. Made from the same Shell thumbnail the zone's preview is cut from, in the same background step.
- **A gone file's tile**: a double-click also puts its URL back (as the click and the drag); its menu shows Save… greyed
  and Remove from history only. A tile whose file is there keeps a file tile's entries — Copy, Copy PNG, Copy full path,
  Open file location, Find similar images — plus Save… and Remove from history. No heart on any download tile.
- **Remove from history** is a submenu whose single item, *Remove this download*, does it — the confirming pattern of
  RULES.md § People — rather than a dialog. Clear history… and a lowered limit ask with a message box.
- **`--new-instance`**: records nothing, not even in memory for its session; a removal or a trim acts on the list it
  shows, never saved. An unreadable list is left as it is there (no `.bak`), shown empty.
- **The tile cache** of decoded thumbnails starts over past 600 pictures, and is released with the other thumbnails while
  the window is hidden (RULES.md § Memory While Hidden).
- **The limit test** lives in `DownloadHistoryTests` (`DownloadHistory.LimitOf`): there is no `AppSettingsTests`, and
  `AppSettings` reads the settings file next to the test runner.
- **Docs**: a RULES.md § Download History section; GLOSSARY rows *Download history* and *Downloads view*; README's
  Downloads view bullet; SHORTCUTS' Ctrl+F row — each in both languages.

### Iteration 5 — 2026-11-21 — ⚙️ Post-implementation — Test instance loads shown

Tested by hand: a content loaded in the agent's `--new-instance` launch never showed in the Downloads view — the
instance recorded nothing, not even in memory (Iteration 4's choice), so the feature looked broken in every test
launch. The user dismissed the question offering memory or a normal launch and asked to continue: the recommended option
is taken. A `--new-instance` now keeps its loads **in memory** for its session — the entry at the top, its thumbnail held
as a bitmap — and still writes nothing to the disk.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 3, 5 | 2026-11-20, 2026-11-21 | Store, setting and URL zone; Downloads view; ⚙ submenu — three commits; a test instance's loads in memory |
| Unit tests | 3, 5 | 2026-11-20, 2026-11-21 | `DownloadHistoryTests` created, `ViewCycleTests` updated; the in-memory test — 19 passed |
| README | 3 | 2026-11-20 | English and French |
| RULES.md, GLOSSARY.md (+ `.fr.md`) | 3 | 2026-11-20 | § Download History; two glossary rows, the file explorer row |
| SHORTCUTS.md (+ `.fr.md`) | 3 | 2026-11-20 | The Ctrl+F row |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Where is the download history shown? | A view of the file explorer, in tiles like the GIPHY views | 2026-11-20 |
| 2 | A history file deleted from the disk: what does a click or a drag do? | Puts its URL back into the URL zone's field | 2026-11-20 |
| 3 | Which downloads enter the history? | The URL zone's only | 2026-11-20 |
| 4 | Is the subject straightforward or tricky? | Straightforward — one exploration pass | 2026-11-20 |
| 5 | The temp folder emptied at start-up: keep it so, or keep the files the history holds? | Emptied as before: the history keeps the URL and the thumbnail, the file lives one session | 2026-11-20 |
| 6 | The thumbnail's stored size? | 256 px on its longer side | 2026-11-20 |
| 7 | The same URL loaded again: one entry moved up, or a second one? | One entry, refreshed and moved to the top | 2026-11-20 |
| 8 | Lowering the limit or None: entries dropped at once, or as new ones arrive? | At once, after a confirmation saying how many go; None empties the history | 2026-11-20 |
| 9 | Does the search box filter the Downloads view? | Yes, locally by name and URL as the user types, whole words first | 2026-11-20 |
| 10 | Removing entries by hand: per tile, a Clear history…, both, none? | Both, each confirmed | 2026-11-20 |
| 11 | Does a `--new-instance` record its loads? | No: it reads the history, writes nothing into it | 2026-11-20 |

---

*Last updated: 2026-11-20*
