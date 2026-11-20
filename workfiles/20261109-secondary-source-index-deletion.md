# Secondary Source Index Deletion

> Working document — removing a secondary source must leave no index of it on disk.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

RULES.md § Secondary Sources already states that *a removed source's index is deleted once its work is
over*, and the code does it: `FileExplorerPanel.ApplySources` cancels the removed source's scan and run, then
`DeleteSourceIndexAsync` awaits `SourceRoot.Work` and calls `SecondarySources.DeleteIndex`, which deletes
`index\secondary-sources\<id>\` recursively. Yet the user observed a removed source's index folder **left on
disk**.

Goal: a removed source's index goes for sure — at removal, and, when that fails or never ran, at the next
start — and the removal's confirmation says how much room it frees.

Components: `Explorer/SecondarySources.cs`, `UI/FileExplorerPanel.Sources.cs`, `UI/SecondarySourcesWindow.cs`,
`Program.cs` (start-up cleanups), `Resources/Strings*.resx`, RULES.md § Secondary Sources.

---

## Diagnosis

Read in the code (2026-11-09), no reproduction yet:

| Route | Finding |
|---|---|
| Window → `MainForm.EditSecondarySources` → `SecondarySourceEntries` setter → `ApplySources` | Called on every removal, after the settings are saved (even when saving fails) |
| `ApplySources` | Marks the source `Removed`, cancels `Scan` and `Extraction`, leaves it if open, starts `DeleteSourceIndexAsync` (fire-and-forget) |
| `SourceRoot.Work` | Holds the scan (`ScanSourceAsync`) and the run (`StartSourceRun`); the passes' saves (`TrySave`) all happen inside `Extract`, awaited by the run — no writer found outside `Work` but *Forget visual analysis…*'s fire-and-forget save of an unloaded source's texts |
| `DeleteIndex` | `Directory.Delete(recursive)` once — **no retry**; an `IOException` (a file still held for a moment: antivirus, Search indexer, a save finishing) leaves the folder, said once on the status line (`SourcesIndexNotDeleted`), easily missed |
| App closed while the removed source's work is still cancelling (a Caption step takes seconds) | The deletion never runs; **nothing catches it later** |
| A source taken out of `settings.json` by hand, or removed by another instance sharing the exe's folder | `ApplySources` at start-up only adds/keeps: an index folder matching no source is **never** looked at |

So the likely causes are a transient lock with no retry, or a deletion cut short by the exit; the second
safety net — the start-up cleanup the user asked for — covers both, and every other way an orphan appears.

On the user's Debug build today, `index\secondary-sources\` holds exactly the two folders of the two sources
in `settings.json` (`195cc95434b4b37e` = `X:\Dropbox\Images IA`, `08c786b4ada766a9` = `X:\Dropbox\Ventes\2026`):
no orphan to look at.

---

## Deletion at Removal

- `SecondarySources.DeleteIndex` **retries** on `IOException` / `UnauthorizedAccessException`: 5 attempts
  (`DeleteAttempts`), 200 ms apart (`DeleteRetryDelay`), off the UI thread, through `DeleteFolder`; then throws
  the last error as before.
- A failure is still said on the status line (`SourcesIndexNotDeleted`); its text adds *— the next start tries
  again*.
- Nothing else changes in `ApplySources` / `DeleteSourceIndexAsync`: the work awaited, then the deletion.

---

## Start-Up Cleanup of Orphans

- At start-up, the **normal instance only** (never a `--new-instance`, which makes no write of its own accord —
  RULES.md § Single Instance) deletes every folder of `index\secondary-sources\` whose name is **not the id of a
  source** of `AppSettings.SecondarySources` (`SecondarySources.IdOf`).
- Only folders named like an id (16 lowercase hex digits) are touched; anything else there is left alone.
- Started in `Program.Main` next to the other start-up cleanups (`UrlDownloads.Clean`, `GiphyFiles.Clean`): the
  sources read from the settings on the UI thread, the folders deleted in a `Task.Run`. An orphan holds no source's
  index by definition, so it never races a source's own load.
- One definition: `SecondarySources.Orphans(folderNames, sources)` gives the folders to delete (pure, tested),
  `SecondarySources.CleanOrphans(sources)` deletes them and gives how many went, a failure left for the next start
  (`CleanOrphans(root, sources)` taking the folder, for the tests).
- **Said only when it deleted something**: `Program.Main` hands the task to the window
  (`MainForm.OrphanIndexesAtStart`); once the window shows, `ShowOrphanIndexesAsync` awaits it and the status line
  says *Indexes of removed secondary sources deleted: 2* (`SourcesOrphansDeleted`, French *Index de sources
  secondaires retirées supprimés : 2*); nothing is said otherwise, nor for a failure (tried again at the next start).

---

## Removal Confirmation

- The confirmation of the sources window (`SecondarySourcesWindow.RemoveSelected`, `SourcesRemovePrompt`)
  already says the index is deleted and the folder untouched; it **adds the room freed**: the size the index
  folder takes on disk (`SecondarySources.IndexSize(sourceFolder)`, the sum of its files' lengths), formatted
  like the Component updates window's sizes (`ComponentsWindow.SizeText`: `412 kB`, `12.5 MB`), in a prompt of its
  own (`SourcesRemovePromptSize`: *…is deleted, freeing 12.5 MB.*).
- No index on disk yet (a source never opened) → the prompt as today, without the size.
- English and French texts changed together (RULES.md § UI Language).

---

## What Is Not an Index

- The **decisions on the people** (`people.json`) are kept: the faces of a removed source pinned to a person or
  excluded from one stay, each with its copy of the embedding, so re-adding the source finds its faces in their
  people again. Only `index\secondary-sources\<id>\` goes.

---

## Documentation

- RULES.md § Secondary Sources: a bullet of its own, *A removed source leaves no index*.
- GLOSSARY.md / GLOSSARY.fr.md *Secondary source*: "a removed one's index deleted" stays true — unchanged.
- README / README.fr § Secondary sources: the removal's parenthesis says the confirmation gives the room freed and
  the next start finishes a failed deletion.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| `Orphans` gives the id-named folders matching no source, case ignored | `tests/ImageGridFusion.Tests/Explorer/SecondarySourceIndexTests.cs` | Create |
| `Orphans` leaves a folder not named like an id | same | Create |
| `Orphans` gives nothing when every folder is a source's | same | Create |
| `FolderSize` (under `IndexSize`) sums the files of a folder; 0 when it does not exist | same | Create |
| `DeleteFolder` (under `DeleteIndex`) deletes the folder, does nothing when it does not exist, waits for a file held a moment | same | Create |
| `CleanOrphans` deletes the orphans only, counts them, and does nothing without the folder | same | Create |

---

## Open Questions

- [x] ~~Start-up cleanup: silent, or a status line saying how many orphan indexes were deleted?~~ → The status
      line says it, only when at least one was deleted
- [x] ~~Faces of the removed source pinned to a person in `people.json`: kept or forgotten with the index?~~ →
      Kept: they are decisions, not an index
- [x] ~~Reproduction: when the folder stayed, was a 🔄 analysis running in that source, or was the app closed
      soon after the removal?~~ → Not remembered; the design covers every case

---

## Design Iterations

### Iteration 1 — 2026-11-09

Scoping answers: the user saw a removed source's index folder left on disk (a bug); orphans are cleaned at
start-up; the removal's confirmation gives the room freed; the subject is expected to be straightforward.
Code read: the deletion exists but runs once, without retry, and is lost when the app closes first; nothing
ever deletes an orphan. Proposed: retries at removal, start-up cleanup of the folders matching no source by the
normal instance, the size in the confirmation.

### Iteration 2 — 2026-11-10

Answers: the start-up cleanup says on the status line how many orphan indexes it deleted, nothing otherwise;
the pinned and excluded faces of a removed source stay in `people.json`; the reproduction context is not
remembered. No open question left.

### Iteration 3 — 2026-11-10 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree (`feature/secondary-source-index-deletion`).

### Iteration 4 — 2026-11-10 — 🧭 Implementation choices

- **No rule broken.**
- The tested building blocks take a folder (`DeleteFolder`, `FolderSize`, `CleanOrphans(root, …)`), so the tests
  work in a temp folder and never next to the test exe; `DeleteIndex`, `IndexSize` and `CleanOrphans(sources)` call
  them on the real folders.
- The orphan cleanup's count reaches the status line through a `Task<int>` handed from `Program.Main` to the window
  (`MainForm.OrphanIndexesAtStart`, awaited in `ShowOrphanIndexesAsync` after the components' start-up status),
  rather than a synchronous cleanup before the window.
- The room freed is formatted by `ComponentsWindow.SizeText` (decimal `kB` / `MB`, as the Component updates
  window's uninstall prompt), not `MainForm.FileSize` (private, binary units).
- The confirmation with a size is a new text, `SourcesRemovePromptSize`; `SourcesRemovePrompt` stays for a source
  with no index yet.
- The start-up wiring and the confirmation share one commit: both use texts added to the same two `.resx` files in
  one edit.
- Not checked in the app: the start-up cleanup only runs in the normal instance, and the agents launch with
  `--new-instance`; the unit tests cover it.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 3 | 2026-11-10 | `SecondarySources` retries, orphans, size; `Program.Main` cleanup; `MainForm` status line; removal prompt; texts EN / FR |
| Unit tests | 3 | 2026-11-10 | `SecondarySourceIndexTests`, 11 tests, passing |
| README | 3 | 2026-11-10 | README.md and README.fr.md § Secondary sources |
| RULES.md | 3 | 2026-11-10 | § Secondary Sources, *A removed source leaves no index* |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | What did you observe? | The removed source's index folder stayed on disk | 2026-11-09 |
| 2 | Clean orphan index folders at start-up? | Yes, at start-up (normal instance) | 2026-11-09 |
| 3 | Confirmation when removing a source? | Confirm, with the room freed | 2026-11-09 |
| 4 | Depth of the subject? | Straightforward | 2026-11-09 |
| 5 | Start-up cleanup: silent or said? | Status line, only when something was deleted | 2026-11-10 |
| 6 | Pinned faces of a removed source: kept or forgotten? | Kept | 2026-11-10 |
| 7 | Reproduction context? | Not remembered | 2026-11-10 |

---

*Last updated: 2026-11-10*
