# Explorer Faster Thumbnails

> Working document — the file explorer's tiles given a picture at once from a thumbnail cache of the app's own, on
> disk, filled as the tiles show and by a background pass.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

`workfiles/20261120-explorer-progressive-thumbnails.md` made the tiles climb **steps** (5 to 50 % of the tile, then
100 %), the steps below 100 % read from **Windows' thumbnail cache only**. It is still not fast enough: a file Windows
has no thumbnail of skips every low step and waits for a full Shell extraction — costly for a video, and the base folder
holds many (3 110 files indexed on 2026-11-20, a large share of MP4s).

The goal: **a picture for every tile at once, whatever Windows' cache holds**, from a **thumbnail cache of the app's
own**, on disk — small, even barely legible, then sharper — read on demand and never held in memory beyond the picture
a tile shows.

Components: `UI/ThumbnailCache.cs` (`Run`, `Store`, the lowest steps' cache), `Explorer/ThumbnailSteps.cs`,
`Imaging/ShellThumbnail.cs`, `Explorer/ContentPass.cs` and `UI/FileExplorerPanel.cs` (`Extract`, the passes),
`Explorer/SecondarySources.cs` (`IndexFiles`), `Explorer/PassFiles.cs`.

---

## The Disk Cache

- **Fixed sizes in pixels, never percentages** (discussion, 2026-11-20): the steps are shares of the tile, which goes
  from 100 to 1 000 px — a cache in percentages would be invalid at each move of the tile size slider. The cache holds
  **levels** of fixed longer sides, powers of two: **16, 32, 64, 128 px** (the user's choice, 2026-11-20: 128 at most).
- **A step reads the level at or below its size**: the largest level not above the step's side
  (`ThumbnailStore.LevelFor`). A tile's **lowest step** always reads the disk cache first; a **later step** reads it while
  its side does not pass 128 px, else Windows' cache first, the 128 px level when that misses. The steps stay floored at
  32 px (`ThumbnailSteps.MinSide`): the 16 px level answers a step only when its larger levels are missing.
- **A folder climbs every step** now, its steps below 100 % from the disk cache only — a miss sending it to its 256 px
  Shell picture.
- **The aspect ratio is kept**: a level is the thumbnail fitted within N × N, the tile fitting it as it fits the Shell's.
- **Barely legible is fine** (the user, 2026-11-20): the 16 px level is the instant first picture, nothing more.
- **Disk space is no concern, memory is** (the user, 2026-11-20): the cache files are **read on demand**, a tile's entry
  at a time — never loaded whole, never kept in the app's memory. What the operating system caches of them is its own.
- **Packed, never one file per thumbnail**: thousands of small files cost an open and a close each (the antivirus
  scanning), a cluster each, and a slow cleanup. **One pack per level** (`level-16.pack` … `level-128.pack`), records
  appended — key, stamp, format, source side, size, data —, the table of where each entry lies read once and held,
  never the pictures (`ThumbnailStore`).
  - **16 px**: raw pixels, read without a decode.
  - **32, 64, 128 px**: a JPEG, or a PNG when the picture has transparency.
  - **Keyed** like the index: the file's relative path, its size and its last write (`IndexEntry.Stamp`); a changed file
    is written again; the entries of files gone are dropped when the pack is compacted.
- **What it holds** (the user, 2026-11-20): every picture the explorer draws from a file — the **file tiles**, the
  **folder tiles** and the **People faces** — the Details strips reading the files' entries.
  - A **folder** is keyed by its relative path and its last write; its levels are made from its 256 px Shell picture,
    transparency kept: the folder tiles gain the low steps they had none of.
  - A **face** is keyed by its face key (`FaceKeys`) and its file's stamp; its levels are the face crop reduced, the
    rough crop of the file's Shell thumbnail no longer needed when the cache holds it.
- **Transparency kept** (the user, 2026-11-20): a thumbnail with alpha is stored with it — the 16 px cells hold four
  channels, a pack entry with alpha is a PNG, the others JPEG — so the tile's checkerboard still shows.
- **One cache per index**: in the index's folder (`IndexFiles`) — the base folder's in `index\`, each secondary source's
  in `index\secondary-sources\<id>\` — its file names in one constant each, kebab-case (`../CLAUDE.md` § Folder Names,
  § Config Files).

Estimated sizes (not measured): 16 px ≈ 0.6 KB, 32 px ≈ 1 KB, 64 px ≈ 2.5 KB, 128 px ≈ 6 KB a file — ≈ 32 MB for the
3 110 files of the base folder, ≈ 100 MB for 10 000.

---

## Filling

Two routes, both kept (the user's choice, 2026-11-20):

| Route | When | What |
|---|---|---|
| **At display** | A Shell thumbnail obtained for a tile, at any step | Reduced to every level at or below its size not held yet, and written — no extra Shell call |
| **The Thumbnails pass** | In the background, as an indexing pass | Every file of the index lacking its levels: one Shell thumbnail at 128 px, reduced to every level |

- **The pass is a value of `ContentPass`** with its own bar (RULES.md § Content OCR Passes: one pause rule, one save
  cadence), its files from `PassFiles.Of`.
- **An app setting of the ⚙ menu, on by default** (`AppSettings`, *Thumbnails pass*): off, the cache is filled at display
  only.
- **The first pass**, before the Windows OCR pass: the tiles fill before the texts are read.
- **A file Windows' cache lacks is extracted by the Shell** (128 px, not cache-only): slower on the videos, but every
  folder opens fast afterwards.
- **A cloud file** gives the pass **Windows' cached thumbnail only** (`ShellThumbnail.TryLoad`'s `cacheOnly`), never
  downloaded (RULES.md § Cloud Files); none cached, it is left for a later run.
- **A file with no thumbnail** — the Shell giving none — is marked so (`ThumbnailStore.WriteNone`), not asked again until
  it changes; a cloud file Windows' cache misses is left for a later run.
- **The cache is compacted** at the pass's start against the whole index (`ThumbnailPass.Keeps`): a pack is rewritten
  without its replaced entries and those of files and folders no longer indexed once they weigh 1 MB and a quarter of it.
- **The pass covers the files and the folders**; the faces are filled **at display** only — their 100 % step decodes the
  whole image, too costly for a pass over every face.
- **Secondary sources**: their cache is filled at display, and by the pass only within their own 🔄 run (RULES.md
  § Secondary Sources: analysed on demand).
- **The folder being looked at first** (the user, 2026-11-21): while the folder view shows a folder — of the base folder
  or of the secondary source the pass runs on —, the pass makes the files and folders **under it**, its subfolders
  included, before the rest of its queue. Navigating moves the priority at once: the pass orders what is left again
  from its next item, the item in hand finishing (`ThumbnailPass.Ordered`, the open folder given by
  `FileExplorerPanel`). Another view — a search, the favorites, People — leaves the queue in the index's order.
- **One cache per index, never per folder** (discussion, 2026-11-21): reading an entry costs the same in a large pack
  as in a small one; packs per folder would bring back many small files, a search across folders opening many of them,
  and a folder renamed renaming its packs.

## Forgetting

- A ⚙ entry, **Forget thumbnails…** / *Oublier les miniatures…*, deletes every cache's files — the base folder's and
  the secondary sources' — after a confirmation naming the size freed, as *Forget faces…*; the next display and the next
  pass fill them again. Out of the undo history.

---

## Memory

- **A tile holds one picture**: the step shown. A sharper one arriving **replaces and releases** it (the user,
  2026-11-20: unloaded once the real thumbnail is there).
- **The lowest steps' own memory cache stays, but a tile's entry is released once a sharper picture of it shows**
  (`ThumbnailCache.Store`): a tile the main cache drops reads its lowest step again from the disk cache. *Revises*
  `workfiles/20261120-explorer-progressive-thumbnails.md` § Memory.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| A step reads the largest level not above its side; above 128 px, none | `tests/ImageGridFusion.Tests/Explorer/ThumbnailDiskCacheTests.cs` | Create |
| A thumbnail written then read back at each level, its aspect ratio kept | `tests/ImageGridFusion.Tests/Explorer/ThumbnailDiskCacheTests.cs` | Create |
| A file changed (size or last write) misses its entry; written again, it hits | `tests/ImageGridFusion.Tests/Explorer/ThumbnailDiskCacheTests.cs` | Create |
| Compaction drops the entries of files no longer in the index, keeps the others | `tests/ImageGridFusion.Tests/Explorer/ThumbnailDiskCacheTests.cs` | Create |
| A corrupt or truncated pack reads as misses, never throws | `tests/ImageGridFusion.Tests/Explorer/ThumbnailDiskCacheTests.cs` | Create |
| The schedule with the disk cache: the lowest step served from it, the Shell asked only past it — *not written: the schedule is unchanged, the disk read lives in `ThumbnailCache.Run` (UI, the Shell)* | `tests/ImageGridFusion.Tests/Explorer/ThumbnailScheduleTests.cs` | — |
| The pass's compaction keeps the indexed files, their folders and their faces' keys, drops the others | `tests/ImageGridFusion.Tests/Explorer/ThumbnailDiskCacheTests.cs` | Create |
| A pack cut short keeps its whole records; a store that does not write keeps nothing | `tests/ImageGridFusion.Tests/Explorer/ThumbnailDiskCacheTests.cs` | Create |
| A thumbnail with alpha read back with its alpha; one without, opaque | `tests/ImageGridFusion.Tests/Explorer/ThumbnailDiskCacheTests.cs` | Create |
| A folder's entry misses once its last write changes; a face's once its file's stamp changes | `tests/ImageGridFusion.Tests/Explorer/ThumbnailDiskCacheTests.cs` | Create |
| The pass's setting: on by default, read from the settings — *not written: `AppSettings` reads the settings file next to the exe* | `tests/ImageGridFusion.Tests/Explorer/ThumbnailStepsTests.cs` | — |

---

## Open Questions

- [x] ~~The Thumbnails pass: always on, or an app setting of the ⚙ menu (off / on by default)?~~ → A ⚙ setting, on by default
- [x] ~~Its place among the passes: first, before the Windows OCR pass, so the tiles fill before the texts?~~ → First
- [x] ~~A file Windows' cache lacks during the pass: extracted by the Shell (a video costly), or left for its display?~~ → Extracted by the Shell
- [x] ~~Cloud files: the pass takes Windows' cached thumbnail only, or leaves them out like the other passes?~~ → Windows' cached thumbnail only
- [x] ~~Folder tiles and People faces: in the disk cache too, or files only?~~ → Files, folders and faces
- [x] ~~A thumbnail with transparency (a PNG, a sticker): kept with its alpha (larger), or flattened over white?~~ → Alpha kept
- [x] ~~A ⚙ entry to forget the thumbnail cache (delete its files), as *Forget faces…*?~~ → Yes
- [x] ~~Secondary sources: their cache filled by their 🔄 run only, like their other passes?~~ → Yes, plus at display

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-20

The user found the progressive thumbnails still too slow and asked for leads, suggesting a cache of 16 × 16 thumbnails.
Leads offered: a disk cache of small thumbnails, a background pass filling it, fast decoders for Windows' cache misses
(EXIF thumbnail, WIC scaled decode), a dominant color or blurhash in the index, a timing probe. Discussed: fixed pixel
levels rather than percentages, packed files rather than one per thumbnail, unloaded once sharper; disk space no concern,
memory is. Chosen: levels 16 to 128 px, filled at display and by a pass, no timing probe, a straightforward subject.

### Iteration 2 — 2026-11-20

The Thumbnails pass settled: a ⚙ setting on by default, the first pass, a missing thumbnail extracted by the Shell, a
cloud file from Windows' cache only.

### Iteration 3 — 2026-11-20

The cache covers the files, the folders and the faces, keeps transparency, has a *Forget thumbnails…* entry, and a
secondary source's pass runs within its 🔄 only. Decided with them: the pass fills the files and the folders, the faces
at display only (their full decode too costly for a pass). Every open question answered.

### Iteration 4 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree on `feature/explorer-faster-thumbnails`.

### Iteration 5 — 2026-11-20 — 🧭 Implementation choices

The choices the run took on its own; no project rule was broken.

- **One pack format for every level**: the 16 px level is raw pixels in the same appended records as the others, not
  fixed-size cells — read without a decode all the same, and one format to write, read and compact.
- **The lowest steps' memory cache kept**, each entry released once a sharper picture of its tile shows, rather than
  removed: the loaded pages can hold more tiles than the main cache, which would otherwise evict and reload their lowest
  steps in a loop.
- **The steps stay floored at 32 px**: the 16 px level is the fallback of a step whose larger levels are missing.
- **Past 128 px**, a later step asks Windows' cache first, the disk's 128 px level when it misses; the lowest step always
  reads the disk first.
- **Folders climb every step**, their steps below 100 % from the disk cache only.
- **Stamps**: a file's size and last write, a folder's last write, a face's its file's.
- **No thumbnail** is marked, so the pass does not ask the Shell again until the file changes.
- **Compaction** at the pass's start, against the whole index, once the dead entries of a pack weigh 1 MB and a quarter
  of it.
- **The pass's value** in `ContentPass` comes last, first in `ContentPasses.All`, so the bars' indexes — the first the
  scan's — are unchanged; its bar slate grey; its ⚙ icon 🎴, *Forget thumbnails…* the shared 🗑️.
- **Names**: the setting `ThumbnailsPass`; the ⚙ entries *Thumbnails pass* / *Passe des miniatures* and *Forget
  thumbnails…* / *Oublier les miniatures…*, after *Thumbnails loaded at once*.
- **A `--new-instance` writes the cache too**, like the index, so a test instance fills it; **one writer per pack** — a
  pack another process writes already is opened for reading only —, so two instances of one exe never append to the same
  file. The first draft made a `--new-instance` read only, as the icon cache: a test instance would never have filled it.
- **Two Test Impact rows not written**: the schedule's (unchanged — the disk read lives in `ThumbnailCache.Run`, on the
  Shell) and the setting's default (`AppSettings` reads the exe's settings file); the pass's compaction keys tested
  instead.

### Iteration 6 — 2026-11-21 — ⚙️ Post-implementation — merge into main

The merge into `main` was committed by another session working in the same checkout while its conflicts were being
resolved (`9fe12a6`), conflict markers left in the READMEs, the glossaries and `MainForm.cs`. Fixed on the branch:
`main`'s side kept — its ⚙ menu now grouped in submenus — the *Thumbnails pass* and *Forget thumbnails…* placed in the
**File explorer** submenu, the toggle with its settings, the forgetting last after a separator.

### Iteration 7 — 2026-11-21 — ⚙️ Post-implementation — the folder being looked at first

Asked why one pack per index rather than per folder: the reading cost does not depend on the pack's size, and the gain
the user meant — the thumbnails made where they look — comes from the pass's order. Agreed: the pass makes the open
folder and its subfolders first, the priority following the navigation (§ Filling).

---

## Implementation Log

Which delivery steps are done, and in which iteration. A step that does not apply
says so rather than staying blank.

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 4, 7 | 2026-11-20, 2026-11-21 | `ThumbnailStore`, `ThumbnailStores`, `ThumbnailPass`; `ThumbnailCache.Run`; the pass in `Extract`; ⚙ entries |
| Unit tests | 4, 7 | 2026-11-20, 2026-11-21 | `ThumbnailDiskCacheTests` — 15 tests; the thumbnail suites, 30 passing |
| README | 4, 6, 7 | 2026-11-20, 2026-11-21 | File explorer and ⚙ menu, both languages |
| RULES.md / GLOSSARY | 4, 6, 7 | 2026-11-20, 2026-11-21 | § Explorer Thumbnails, § Content OCR Passes; a *Disk thumbnail cache* row in both glossaries |

---

## Q&A Log

Questions asked by the agent during design, with user responses.

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Which leads to keep? | Discussed instead: the cache's resolution, sprite or one file per thumbnail; ≈ 10 MB fine; unloaded once the real thumbnail is loaded; barely legible first is fine; every step stored | 2026-11-20 |
| 2 | Up to which size are the levels stored? | 128 px (disk space no concern, as long as nothing stays in memory) | 2026-11-20 |
| 3 | How is the cache filled? | At display and by a background pass | 2026-11-20 |
| 4 | Measure where the time goes first? | No measurement | 2026-11-20 |
| 5 | Straightforward or tricky? | Straightforward | 2026-11-20 |
| 6 | The pass: always on, or a setting? | A ⚙ setting, on by default | 2026-11-20 |
| 7 | The pass's place: first? | First | 2026-11-20 |
| 8 | Windows' cache missed during the pass: extract, or leave? | Extract by the Shell | 2026-11-20 |
| 9 | Cloud files in the pass? | Windows' cached thumbnail only | 2026-11-20 |
| 10 | Folder tiles and faces in the disk cache? | Files, folders and faces | 2026-11-20 |
| 11 | Transparency: alpha kept, or flattened? | Alpha kept | 2026-11-20 |
| 12 | A ⚙ entry to forget the cache? | Yes | 2026-11-20 |
| 13 | Secondary sources: filled by their 🔄 run only? | Yes | 2026-11-20 |
| 14 | Go: scope, and where? | Code, unit tests and documentation, in a worktree | 2026-11-20 |
| 15 | Merge the branch into main? | Merge | 2026-11-21 |
| 16 | Who commits the fix of main's conflict markers? | The other session | 2026-11-21 |
| 17 | Why one pack per index, not per folder (first level or below)? | Explained; the pass's priority proposed instead | 2026-11-21 |
| 18 | Give the folder being looked at the pass's priority? | Yes, its subfolders with it, following the navigation | 2026-11-21 |

---

*Last updated: 2026-11-21*
