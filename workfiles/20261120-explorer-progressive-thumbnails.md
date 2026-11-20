# Explorer Progressive Thumbnails

> Working document — the file explorer's tiles shown at once in a very low resolution, then refined step by step,
> the visible tiles first.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

Opening a folder, a search or a view of the file explorer leaves its tiles blank for a long time: each one waits for
its thumbnail at full quality, one after the other. The user picks an image in 90 % of the cases from a rough picture:
a pixelated thumbnail shown at once is worth more than a sharp one shown late.

The goal: **every tile of the loaded pages gets a picture as fast as possible**, then the pictures are refined in
**steps** — fractions of the size the tile is drawn at — the visible tiles before the others, each step of the visible
tiles running alongside the previous step of the next pages.

Covered (scoping, 2026-11-20): the **file tiles** (folder view, search, favorites), the **folder tiles** and the Details
view's **folder strips**, the **People view**'s face tiles, and the **GIPHY views**' thumbnails.

Components: `UI/ThumbnailGrid.cs` (`ThumbnailCache`, its paint path), `Imaging/ShellThumbnail.cs`, `UI/FaceCrops.cs`,
`UI/OnlineThumbnails.cs`, `Web/Giphy.cs`, `UI/AppSettings.cs`, the ⚙ menu (`MainForm`).

---

## Current State (exploration, 2026-11-20)

| Tiles | Source | Size asked | Worker | Cache |
|---|---|---|---|---|
| Files | Shell, `IShellItemImageFactory.GetImage` (`ThumbnailOnly \| BiggerSizeOk`), `ShellThumbnail.cs:28-56` | The tile's **bucket** — 256, 512 or 1024 px, the smallest not below the tile's width (`ThumbnailGrid.UpdateBox`, `Buckets` :113) — then fitted to `side × side·3/4` (`Fit`, :2364) | `ThumbnailCache` (:2145): **one worker**, a **FIFO** queue fed by the paint (`TryGet` → `Request`) | In memory, LRU, one fitted bitmap per key, 16 to 200 entries within 64 MB; none on disk but Windows' own |
| Folders | Shell, `TryLoadFolder` — always 256 px, the only size Windows gives with transparency | 256 | The same worker and queue as the files | The same |
| Details strips | Shell, a file's thumbnail at 256, fitted into 128 × 96 | 256 | `_stripThumbnails`, a second `ThumbnailCache`, its own worker | Its own, up to 1 000 |
| People faces | `FaceCrops.Load`: the **whole image decoded** (`ContentExtractor.DecodePixels`), cropped around the face, reduced | The tile's box | The files' worker and queue | The last decoded image kept raw while its faces follow |
| GIPHY | CDN, `images.fixed_width_downsampled` (animated GIF, 200 px wide), `Giphy.cs:127-138` | One rendition | `OnlineThumbnails`: 4 at once, requested at paint | In memory, LRU 200, per row key |

What it means for this work:

- **Visible-first is accidental**: a tile is asked for when painted, so the first ones asked are the visible ones — but a
  scroll leaves the tiles scrolled away queued **before** the new visible ones; nothing is cancelled but on a new list.
- **One picture per key, one size**: no level, no upgrade. A change of bucket (the tile size slider) **clears** the cache:
  every tile goes blank until reloaded.
- **One worker** for the files, the folders and the faces.
- **The Shell's cost does not follow the size asked**: with `BiggerSizeOk`, Windows answers from its thumbnail cache at the
  nearest size it holds — or extracts the thumbnail first, the same cost whatever the size. A small step is cheap **when
  Windows' cache holds the file**; for a file never thumbnailed, the first picture costs an extraction anyway. The flag
  `SIIGBF_INCACHEONLY` (unused today) answers from the cache only — a lead, not verified.

---

## Steps

A **step** is a fraction of the size the tile is drawn at: the thumbnail is asked at that fraction of the tile's box,
then drawn **enlarged** to the tile — pixelated, on purpose.

- **The ladder**: the steps in use, from the lowest to 100 %. **100 % is always the last step**.
- **Configurable among logical values** (scoping, 2026-11-20): the user picks the steps among a fixed set —
  **5 %, 10 %, 25 %, 33 %, 50 %** — never a free percentage: an app setting, a ⚙ submenu *Thumbnail steps* of checkable
  values, **100 %** listed always checked and greyed (`AppSettings.ThumbnailStepPercents`, a JSON array in `settings.json`).
- **The default ladder**: **10 → 25 → 50 → 100 %**.
- **A tile never goes back down**: a step is shown only when it is above the one shown; the tile keeps its picture until
  the next one arrives.
- **The steps below 100 % are read from Windows' cache only** (`SIIGBF_INCACHEONLY`): a file Windows has a thumbnail
  of answers at once, at the step's size; a file it has none of skips them and goes **straight to 100 %**, extracted
  once. A small step never costs an extraction.
- **A step below what Windows answers cheaply** brings nothing: a step's size is floored at **32 px**
  (`ThumbnailSteps.MinSide`), and a step no sharper than the one before it is dropped (`ThumbnailSteps.Sides`) — 5 % and
  10 % of a 256 px tile are one step. No measurement was run to set it.

---

## Scheduling

The order the user described, generalised — a request's **priority** is its **step**, then its **band**:

| Band | Tiles |
|---|---|
| Visible | The tiles in the viewport |
| Ahead | The loaded pages after the viewport, nearest first |
| Behind | The loaded pages before the viewport, nearest first |

1. **The lowest step of every loaded tile** — visible first, then ahead, then behind.
2. Then, **for each next step**: the visible tiles at that step **alongside** the ahead tiles at the step below, the
   tiles behind two steps below — so the visible tiles reach 100 % while the next pages already have a picture.
   (`ThumbnailSchedule.PeekRanked`: a step's rank is 0 for the lowest, else its index plus its band's lag.)
3. A tile **Windows' cache missed** goes to its last step ranked as the step after the lowest — never before the other
   tiles' lowest steps, which cost nothing.
4. The tiles not loaded (beyond the loaded pages) are never asked for (scoping, 2026-11-20).

- **A scroll re-orders** the queue: the bands are computed again from the new viewport — at the paint, whenever the
  scroll, the list, the height or the layout changed (`ThumbnailGrid.UpdateWanted`) —; a request for a tile gone out of
  the loaded pages is dropped. The request in flight finishes, refused.
- **Only the tiles nearest the view climb**: as many as three quarters of the main cache's capacity climb every step; the
  others their lowest only — a folder, whose one step is its last, none — so a picture loaded never evicts the next.
- **Several workers**: the Shell is called from several threads at once (`ThumbnailWorkers`, pool threads, as before);
  the faces' full decodes count among them. Their number is an **app setting**, a ⚙ submenu *Thumbnails loaded at once*
  of values **1 to 8**, one item each, **4** by default (`AppSettings.ThumbnailWorkers`); a change applies to the next
  requests, the one in flight finishing.
- **One pool of workers** for the file tiles, the folder tiles, the faces and the Details strips: each cache keeps its
  own schedule, and a worker takes the step that comes first across them — the strips' cells taking their row's band,
  their position their row's times 64 plus their place in the strip.
- **The tile size changing** keeps every picture as it is, enlarged or reduced, and asks for the steps again at the new
  size: no tile goes blank.

---

## Per Kind of Tile

| Tiles | Lowest step | Next steps |
|---|---|---|
| Files | Shell at the step's size | Shell at each step's size |
| Folders | **One step**, 256 as today — the only size Windows gives with transparency — in the scheduler's order, its band and the workers | None |
| Details strips | Shell at the step's size, of the strip's cell | Up to the strip's cell, 128 × 96 |
| People faces | **A crop of the file's Shell thumbnail**, from Windows' cache only, the face box scaled to it — rough on a small face, never a full decode | `FaceCrops.Load` at 100 %, the whole image decoded |
| GIPHY | **The still** `fixed_width_small_still` (100 px, a GIF of one frame), else `fixed_width_still`; missing, the item keeps the animated one only | The animated `fixed_width_downsampled`; every still before every animated GIF, then the tiles painted last first — nothing dropped on a scroll |

- **GIPHY keeps its own downloads** (`OnlineThumbnails`, the CDN's 4 at once): the steps and the bands are the same, its
  ladder fixed — the still, then the animated GIF — never the setting's percentages.

---

## Memory

- **The lowest step is kept apart**: a small cache of its own holds the lowest step of every loaded tile, so a tile the
  main cache evicted shows its rough picture again at once, then climbs the steps again. Dropped with its list.
- **The main cache holds one picture per tile**, the higher step replacing the lower one, within its 64 MB budget as today.
- **The lowest steps' cache** holds 200 to 4 000 pictures within 32 MB; GIPHY's stills up to 400, a still dropped once its
  animated GIF arrives.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| The order of the requests: the lowest step of every loaded tile first, visible → ahead → behind; then the visible tiles at a step alongside the ahead tiles at the step below | `tests/ImageGridFusion.Tests/Explorer/ThumbnailScheduleTests.cs` | Create |
| A scroll re-orders the queue and drops the tiles out of the loaded pages | `tests/ImageGridFusion.Tests/Explorer/ThumbnailScheduleTests.cs` | Create |
| A tile never goes back down a step; a step arriving late is ignored | `tests/ImageGridFusion.Tests/Explorer/ThumbnailScheduleTests.cs` | Create |
| The workers' setting: 1 to 8, 4 by default, an out-of-range value in the settings clamped | `tests/ImageGridFusion.Tests/Explorer/ThumbnailStepsTests.cs` | Create |
| A step below 100 % missing from Windows' cache goes straight to 100 % | `tests/ImageGridFusion.Tests/Explorer/ThumbnailScheduleTests.cs` | Create |
| The ladder: the steps from the setting, sorted, 100 % always last, a step floored at its minimum size, an unknown value in the settings ignored | `tests/ImageGridFusion.Tests/Explorer/ThumbnailStepsTests.cs` | Create |
| A tile evicted from the main cache shows its lowest step at once | `tests/ImageGridFusion.Tests/Explorer/ThumbnailScheduleTests.cs` | Create |
| A face's lowest step: its box scaled from the image onto the Shell thumbnail | `tests/ImageGridFusion.Tests/UI/FaceCropsTests.cs` | Create |
| GIPHY: the still rendition read when present, the item kept without it | `tests/ImageGridFusion.Tests/Web/GiphyTests.cs` | Create |

---

## Open Questions

- [x] ~~The setting's shape: checkable values or a few ladders?~~ → Checkable values in a ⚙ submenu, 100 % always on
- [x] ~~The default ladder?~~ → 10 → 25 → 50 → 100 %
- [x] ~~A small step costing as much as 100 %?~~ → The steps below 100 % from Windows' cache only, straight to 100 % on a miss
- [x] ~~How many workers?~~ → An app setting, 1 to 8 one menu item each, 4 by default
- [x] ~~Folder tiles: the ladder or one step?~~ → One step at 256, scheduled with the others
- [x] ~~Face tiles: the lowest step?~~ → A crop of the file's Shell thumbnail, then the full decode
- [x] ~~GIPHY: the still first?~~ → Yes, the still then the animated GIF, the visible tiles first
- [x] ~~Memory: the lowest step kept apart?~~ → Yes, a small cache of its own

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-20

Initial design from the user's request and the scoping answers: steps as fractions of the tile's drawn size, chosen among
5 / 10 / 25 / 33 / 50 %, 100 % last; every loaded tile at the lowest step first, then each step's visible tiles alongside
the next pages at the step below; one scheduler for files, folders, strips and faces, several workers, re-ordered on
scroll; no tile ever blank again on a tile size change. Exploration found the single FIFO worker, the cache clearing on a
bucket change, and the Shell's cost not following the size asked — the last one an Open Question for the run's measurement.

### Iteration 2 — 2026-11-20

Q&A 5-8: the steps are checkable values of a ⚙ submenu, 100 % always on; the default ladder 10 → 25 → 50 → 100 %; the
steps below 100 % read from Windows' cache only, a file it has no thumbnail of going straight to 100 %; the workers an
app setting, 1 to 8, 4 by default.

### Iteration 3 — 2026-11-20

Q&A 9-12: the folder tiles keep one step at 256, scheduled with the others; a face's lowest step is a crop of its file's
Shell thumbnail; GIPHY shows its still before the animated GIF, the visible tiles first; the lowest step of every loaded
tile is kept in a cache of its own. Every Open Question answered.

### Iteration 4 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree on `feature/explorer-progressive-thumbnails`.

### Iteration 5 — 2026-11-20 — 🧭 Implementation choices

The choices the run took on its own; no project rule was broken.

- **No measurement**: the minimum step side is 32 px, set by judgement, not by a timing of Windows' cache — the design
  asked for a measurement.
- **A cache miss is ranked as the step after the lowest**: ranking it as the lowest (the first idea) let a visible tile's
  extraction pass the other tiles' near-free lowest steps; a unit test caught it.
- **Climbing cap**: three quarters of the main cache's capacity climb every step; the others keep their lowest step only,
  a folder beyond it nothing until the view comes near — otherwise the pages ahead, climbing to 100 %, would evict the
  visible tiles' pictures in a loop.
- **One pool of workers, one schedule per cache**: the strips' cache keeps its own box and schedule; the pool compares the
  caches' next steps.
- **The view is computed at the paint**, guarded by a signature (scroll, list, height, layout version), rather than from
  each scroll event: every route moving the list is covered by itself.
- **A tile size change** marks the pictures held stale: a step arriving smaller than the stale picture is dropped until a
  sharper one, or the last, comes.
- **GIPHY** drops nothing on a scroll: the requests are ordered by the paint they were last asked at — a time limit would
  have left tiles blank when nothing repaints them. Its still falls back to `fixed_width_still`.
- **Names**: the ⚙ entries *Thumbnail steps* / *Paliers des miniatures* and *Thumbnails loaded at once* / *Miniatures
  chargées à la fois*, icons 🪜 and 👷; the settings `ThumbnailSteps` (a JSON array) and `ThumbnailWorkers`.
- **The face test** lives in `tests/ImageGridFusion.Tests/UI/`, beside the class it tests (`UI/FaceCrops`).

---

## Implementation Log

Which delivery steps are done, and in which iteration. A step that does not apply
says so rather than staying blank.

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 4 | 2026-11-20 | Steps, schedule, cache and workers, settings, GIPHY; a ranking fix after the tests |
| Unit tests | 4 | 2026-11-20 | `ThumbnailScheduleTests`, `ThumbnailStepsTests`, `FaceCropsTests`, `GiphyTests` — 18 passing |
| README | 4 | 2026-11-20 | *Thumbnails sharpening step by step*, the ⚙ menu and the settings file, both languages |
| RULES.md / GLOSSARY | 4 | 2026-11-20 | RULES.md § Explorer Thumbnails; a *Thumbnail step* row in both glossaries |

---

## Q&A Log

Questions asked by the agent during design, with user responses.

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Which tiles does the progressive loading cover? | Local files, folder tiles, People view, GIPHY (GIPHY: "possible?") | 2026-11-20 |
| 2 | Are the steps configurable? | Not free, but logical values — e.g. 50 %, 33 %, 25 %, 10 %, 5 % | 2026-11-20 |
| 3 | How far does the very low step go "for everything"? | The loaded pages | 2026-11-20 |
| 4 | Straightforward or tricky? | Tricky / long | 2026-11-20 |
| 5 | The setting's shape: checkable values or a few ladders? | Checkable values | 2026-11-20 |
| 6 | The default ladder? | 10 → 25 → 50 → 100 | 2026-11-20 |
| 7 | A small step costing as much as 100 %: keep it, or ask it from Windows' cache only? | Windows' cache only | 2026-11-20 |
| 8 | How many workers? | Configurable, 4 by default, 1 to 8 one by one, a menu item each | 2026-11-20 |
| 9 | Folder tiles: one step at 256, or the ladder too? | One step, scheduled | 2026-11-20 |
| 10 | Face tiles: a crop of the Shell thumbnail first, or the full decode only? | The crop first | 2026-11-20 |
| 11 | GIPHY: the still first, then the animated GIF? | Yes | 2026-11-20 |
| 12 | Memory: one picture per tile, or the lowest step kept apart? | Kept apart | 2026-11-20 |

---

*Last updated: 2026-11-20*
