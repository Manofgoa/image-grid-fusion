# Cloud Placeholders

> Working document — files of OneDrive / Dropbox / Google Drive kept "online only" (cloud placeholders,
> visible on the disk but not downloaded) indexed without ever being downloaded by the app.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The file explorer indexes the base folder and the secondary sources, then runs its passes — Windows OCR,
Faces, Vision, RapidOCR, Inverted, Ring, Caption — over the indexed files, reading their pixels or their
text. A sync client's **placeholder** (Cloud Files API: OneDrive, Dropbox, Google Drive in its folder mode)
looks like any file, but reading its content makes Windows download it. The user keeps images there on
purpose: the scan and the passes must never download them.

Goals:

- A placeholder — a **cloud file** (*fichier cloud*) — is **recognised by the scan** from its attributes alone,
  marked in the index (`files.index`), and **left out of every pass** until it is downloaded: its slots stay
  *not done*, so the next scan finding it downloaded analyses it.
- Nothing the explorer does by itself reads a cloud file's content: tiles, face crops, folder thumbnails.
- What the user does with it — a drag into a cell, a double-click, Copy PNG, Find similar images — reads it
  as usual: Windows downloads it then.

Out of scope: pinning / freeing files from the app (Explorer's *Always keep on this device* / *Free up
space*), a provider that flags nothing (§ Detection › Limits).

---

## Detection

- **One definition**, `Explorer/CloudFiles.IsPlaceholder(FileAttributes)`: any of
  `FILE_ATTRIBUTE_RECALL_ON_DATA_ACCESS` (0x400000), `FILE_ATTRIBUTE_RECALL_ON_OPEN` (0x40000) or
  `FileAttributes.Offline` (0x1000). Read from the enumeration's `FileSystemEntry.Attributes` in
  `FileIndex.Scan` — no access to the content — and, for the UI, from `File.GetAttributes` on one path
  (`CloudFiles.IsPlaceholder(string)`: false when the attributes cannot be read).
- A file **present on this device** — downloaded, or pinned (*Always keep on this device*) — carries none of
  them: an ordinary file. `FILE_ATTRIBUTE_UNPINNED` alone (a local file the client may free later) is not a
  placeholder.
- **Limits**: a provider that sets none of these attributes on a file not downloaded is not recognised —
  its files are read, and downloaded, as today. Google Drive's stream mode, a virtual drive of its own, is
  the likely case; nothing on this machine to check it on (`G:` is a local exFAT disk here). Accepted as a
  known limit, said in RULES.md (Q&A 6).

---

## Index

- `IndexEntry.Cloud` (bool): the file was a placeholder when the scan found it. Set by `FileIndex.Scan`
  only — the scan is what reviews it: a file downloaded since is ordinary at the next scan (and a file freed
  since, a placeholder).
- **`files.index` version 4** (`ImageGridFusion index 4`): a fourth tab-separated column per line, `c` for
  a cloud file, empty otherwise. Versions 3 and 2 are still read, their files not cloud until the scan
  writes the index again — the scan runs at every start, so the marking is right after it.
- The same for every index: the base folder's and each secondary source's (`index\secondary-sources\<id>\`
  through `IndexFiles.Of`), one `FileIndex` class for both. The folder view's live listing
  (`FolderListing.Read`) carries the mark too, read the same way.

---

## Passes

- **A cloud file is left out of a pass it has not done**: every pass's files come from `Explorer/PassFiles.Of`
  (`FileExplorerPanel.Read` for the OCR passes, one list per pass for the faces, Vision and captions), which keeps it
  only when that pass is already current for it (`ContentIndex.IsCurrent`, `FaceIndex.IsCurrent`,
  `VisionIndex.IsCurrent`) — the queues never hold it, so `ContentExtractor.Extract` / `DecodePixels` never
  open it.
- **Its slots stay *not done***: nothing is written for it, so once downloaded, the next scan sees an
  ordinary file and the passes take it like a new one.
- **A file freed after its analysis** (*Free up space*) keeps it: freeing changes neither its size nor its
  last write, so its stamp still matches; its words, tags, caption, faces and embedding stay searchable,
  and it counts as **done** in the bars (Q&A 5).
- **The bars' totals** count the files present plus the cloud files already done: a pass can reach 100 %
  with cloud files left (user's choice, Q&A 3). One computation, the pass's file list, shared by the bar's
  first report and its run.
- **The summary line** says how many files are in the cloud: `1 234 files · 56 in the cloud · indexed 14:02`
  (`ExplorerSummaryIndexed` gets a variant, `ExplorerSummaryIndexedCloud`, used when the count is above 0,
  `PassFiles.CloudCount`), for the base folder and for a secondary source open alike.
- **Find similar images** on a cloud file without an embedding embeds it on the spot, as today: a user's
  request, Windows downloads it.

---

## Tiles and Tooltip

- **Thumbnail from Windows' cache only**: the tiles' loader (`ThumbnailGrid` worker) reads the file's
  attributes first; for a placeholder it asks `ShellThumbnail.TryLoad` with `SIIGBF_INCACHEONLY` (0x10) — the
  thumbnail Explorer already made, else none: the tile then shows the type's icon as for a file without
  thumbnail (whatever the tile draws today when `TryLoad` gives null).
- **A ☁ badge** on a cloud file's tile — a white medallion of the heart's size at the **bottom right**, the ☁ glyph
  in blue, like the light bulb's — set from the same attribute read (kept with the thumbnail loaded,
  `ThumbnailCache.IsCloud`), in the thumbnails view and the Details view alike.
- **Folder tiles**: a folder's thumbnail is composed by Windows from its files, which may download them —
  a folder holding a cloud file directly inside it, as its listing's attributes say now
  (`CloudFiles.HoldsPlaceholder`), is asked from the cache only too.
- **Face crops** (People view, the *People* submenu): a face of a cloud file — analysed before it was freed
  — is cut from the cached thumbnail at the same fractions, never decoded from the file; none in the cache:
  the tile's placeholder.
- **The tile tooltip** adds a line, the first of the index's, after the path: ☁ `Not downloaded — analysis
  waiting` when the Windows pass has not read it, ☁ `Not downloaded` when it was analysed before being freed. Drawn
  by `IndexToolTip` like the others (`TileIndex.Cloud`), the ☁ as its icon; whether the file is a placeholder is
  read from its attributes as it hovers, so a file downloaded since the scan shows none.

---

## User Actions

- **Drag into a cell, double-click, Copy PNG, drag onto the search box**: unchanged — the file is read, and
  Windows downloads it meanwhile, the cell showing its loading as any file. Nothing is said beforehand
  (user's choice, Q&A 1).
- Once downloaded, the tile keeps its badge until it is loaded again (a new list, a scroll back); the index
  until the next scan (🔄 or the next start).

---

## Docs

- **RULES.md**: § Content OCR Passes — the cloud files left out; § Secondary Sources — same rule (one line);
  a short § Cloud Files: detection, nothing reads them by itself, user actions read them, a new reader of a
  file's content outside a user's action checks `CloudFiles.IsPlaceholder` first.
- **GLOSSARY.md / .fr.md**: *Cloud file* (*fichier cloud*).
- **README.md / .fr.md**: a line in the file explorer's section.
- `Strings.resx` / `Strings.fr.resx`: the summary variant, the two tooltip lines.
- No shortcut changes: `SHORTCUTS.md` untouched.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| `IsPlaceholder` true for each of the three attributes, false for ordinary and `UNPINNED`-only attributes | `tests/ImageGridFusion.Tests/Explorer/CloudFilesTests.cs` | Create |
| `files.index` v4 round-trips the cloud mark; a v3 file is read, its entries not cloud | `tests/ImageGridFusion.Tests/Explorer/FileIndexTests.cs` | Create |
| A pass's file list leaves out a cloud file not done, keeps one already done, keeps every ordinary file (the selection extracted to a testable static, e.g. `Explorer/PassFiles`) | `tests/ImageGridFusion.Tests/Explorer/PassFilesTests.cs` | Create |

The scan's detection itself reads real attributes; it is checked by hand (§ Manual Check), no unit test
creates a placeholder.

### Manual Check

A placeholder to test on: a copy of a few images in a OneDrive folder, freed with `attrib +U -P` once
uploaded — to be agreed before doing it (it uploads test files to the user's OneDrive), or a folder the
user already has online only.

---

## Open Questions

- [x] ~~1. A file **freed after its analysis** keeps its words, faces and embedding, searchable and counted as
  done — or is it treated as never analysed until downloaded again?~~ → Kept: searchable, counted as done, its
  faces cut from the cached thumbnail.
- [x] ~~2. **Google Drive**: does the user's Drive sync as a folder (Cloud Files API, recognised) or stream on
  a virtual drive (likely not recognised, its files read as today)? Is the latter acceptable as a known limit?~~
  → A known limit: a provider flagging nothing is read as today, said in RULES.md.

---

## Design Iterations

### Iteration 1 — 2026-11-05

Initial design from the brief of the session that started this one and the scoping batch (Q&A 1–4):
detection by attributes at scan time, `files.index` v4 with a cloud column, cloud files left out of the
passes they have not done and of their bars' totals, counted on the summary line, cache-only thumbnails
with a ☁ badge, a tooltip line, user actions unchanged. Exploration done directly (no subagent): the
questions chained — index format → passes → thumbnails.

### Iteration 2 — 2026-11-06

Open Questions answered (Q&A 5, 6): a file freed after its analysis keeps it, counted as done; a provider
that flags nothing — Google Drive's stream drive likely — is a known limit, written in RULES.md. No open
question left.

### Iteration 3 — 2026-11-06 — ✅ Implemented

Go given: code, unit tests and documentation, in a new worktree (`.claude/worktrees/cloud-placeholders`, branch
`feature/cloud-placeholders`, from the workfile's commit).

### Iteration 4 — 2026-11-06 — 🧭 Implementation choices

The user went to sleep during the run: no question asked, every choice taken here.

- **One selection for every pass**, `Explorer/PassFiles.Of(entries, imagesOnly, done)` — extracted from
  `FileExplorerPanel.Read` / `ReadImages`, testable; the faces, Vision and Caption passes each get their own list,
  since "already done" differs per pass.
- **The badge, the folder tiles and the tooltip read the attributes live**, not the index entry: one metadata call,
  on the thumbnails' worker or at hover; a file downloaded since the scan then loses its badge as soon as its tile
  loads again. The passes and the summary keep the index's mark (the scan reviews it).
- **The badge's corner**: bottom right, a medallion like the heart's and the bulb's — free on a file tile (the heart and
  the bulb at the top left, ★ FX at the top right, the closeness label at the bottom left).
- **The tooltip's ☁ is the line's icon**, not part of its text — like 💡 🏷 📝 👨‍🦰; the texts are `Not downloaded`
  and `Not downloaded — analysis waiting` (French: `Pas téléchargé`, `Pas téléchargé — analyse en attente`).
- **A folder's thumbnail is asked from the cache only** when a file directly inside it is a placeholder, read from its
  listing (`CloudFiles.HoldsPlaceholder`) rather than from the index — any folder, inside the index or not.
- **The live folder listing** (`FolderListing.Read`) carries the mark too, so its entries agree with the index's.
- **A bug the tests caught**: `FileIndex.Save` first did not write the fourth column (a scripted edit had not
  applied); fixed in its own commit before the tests were committed.
- **Manual check not done**: no placeholder exists on this machine (none among OneDrive - FWA's files, `G:` a local
  disk), and making one means uploading test files to the user's OneDrive — left for the user.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 3 | 2026-11-06 | Detection, index v4, passes, summary, tooltip, thumbnails, badge, face crops |
| Unit tests | 3 | 2026-11-06 | `CloudFilesTests`, `FileIndexTests`, `PassFilesTests` — 15 passing |
| RULES.md | 3 | 2026-11-06 | § Cloud Files; § Content OCR Passes and § Secondary Sources point to it |
| GLOSSARY | 3 | 2026-11-06 | *Cloud file* / *Fichier cloud*, EN and FR |
| README | 3 | 2026-11-06 | A *Cloud files* bullet in the file explorer's section, EN and FR |
| Manual check | 3 | 2026-11-06 | Not done: no placeholder on this machine (Iteration 4) |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Dragging (or double-clicking) a cloud file into a cell? | Downloaded, as any read: a user's action | 2026-11-05 |
| 2 | The cloud file's tile and tooltip? | Thumbnail from the cache only + ☁ badge; tooltip line | 2026-11-05 |
| 3 | Cloud files in the passes' bar totals? | Left out, counted apart on the summary line | 2026-11-05 |
| 4 | Depth of the exploration? | Straightforward: one pass | 2026-11-05 |
| 5 | Open Question 1 — a file freed after its analysis | Kept: searchable, counted as done | 2026-11-06 |
| 6 | Open Question 2 — Google Drive's mode | A known limit: a provider flagging nothing is read as today | 2026-11-06 |

---

*Last updated: 2026-11-06*
