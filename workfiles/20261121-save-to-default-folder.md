# Save to Default Folder

> Working document — a downloaded content saved in one click into a default folder chosen per kind of media.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

Today **Save…** on a downloaded content (RULES.md § Save Dialogs, `workfiles/20261107-save-downloaded-content.md`)
opens a Save As dialog on the file explorer's open folder (`FileExplorerPanel.SaveFolder`) every time: no save folder
is remembered.

The request (user, 2026-11-21): a **new menu item** saving the downloaded content **straight into a default folder**,
one folder **per kind of media** — video, image, audio… — the folder **asked the first time** a kind is saved, then
kept in **`settings.json`**.

Components concerned:

- `UI/FileExplorerPanel.Save.cs` — `SaveDownloadedAsync(path)`: the copy, the index (`AddSavedToIndex`), the status
  line; `InitSaveDownloaded` / `ShowSaveDownloaded`: the GIPHY tile menu's Save….
- `UI/UrlZone.cs` — its preview's menu (`FileAction.Save`), run by `MainForm.RunUrlFileActionAsync`.
- `UI/MainForm.cs` — the cell menu's `_saveDownloadedCell`, `SaveDownloadedAsync(SourceImage)` (the cell adopting
  the saved file, `SourceImage.AdoptFile`).
- `Web/DownloadedContent.cs` — what a downloaded content is (`Holds`), where a dialog opens (`InitialFolder`).
- `UI/AppSettings.cs` — `settings.json`, its named keys (`LastAddFolder`, `LastSoundtrackFolder` the closest models).
- `Imaging/VideoFrames.IsVideoFile`, `Imaging/SoundtrackFile.AudioExtensions`,
  `Explorer/ContentExtractor` (`ImageExtensions`) — the extensions telling the kinds apart.
- Related, implemented since: `workfiles/20261120-download-history.md` (the Downloads view, whose tiles have
  *Save…* — RULES.md § Download History), `workfiles/20261120-settings-menu-semantic-grouping.md` (the ⚙ menu
  regrouped — RULES.md § Settings Menu).

---

## Scope (agreed 2026-11-21)

- **Wherever Save… is offered** on a downloaded content: the URL zone's preview, a downloaded GIPHY result, a cell
  holding a downloaded file — and the Downloads view's tiles once `20261120-download-history.md` is implemented. The
  new item sits **right after Save…**, with the same enabling (greyed until a GIPHY result is downloaded).
- **Five kinds, five folders**: **Video**, **Image** (a still), **Animated GIF** (a `.gif` file), **GIF video** (a
  GIF delivered as a video — GIPHY's GIFs, downloaded as MP4), **Audio** *(revised 2026-11-21, see Iteration 3)*.
- **Kept in `settings.json`**, through `AppSettings` only (RULES.md § App Settings).
- **Changed from a submenu of the ⚙ menu**: one entry per kind, showing its current folder, to choose it again or
  clear it.

---

## Saving to the Default Folder

- The item copies the file **as downloaded** into its kind's folder, under its **own name** — the same copy as
  Save…, without the dialog.
- **A name already there**: the copy takes a numbered name, `name (2).mp4`, `name (3).mp4`… — nothing is overwritten.
- **First time for a kind** (no folder kept): a **folder picker** asks for it, then it is kept, then the file saved
  there; cancelled, nothing is saved.
- **A kept folder gone** — deleted, or its drive unreachable: the folder picker asks again, as the first time.
- **A file of none of the kinds** (a PDF, a text…): the item is **greyed**, its tooltip saying no default folder
  exists for that kind of file.
- **Its label names the target**: *Save to Videos* — the kind's folder's own name — once the folder is kept; *Save to
  default folder…* while it is not, the `…` saying a picker opens.
- After the copy, everything Save… does afterwards happens too: the file **added to the index** when it lands under
  the base folder or a secondary source (`AddSavedToIndex`), the **cell adopting** the saved file
  (`SourceImage.AdoptFile`), the **status line** saying where it went.
- **No keyboard shortcut**: the context menus only.
- One route for every place offering it, beside `SaveDownloadedAsync` in `FileExplorerPanel.Save.cs`; the copy and
  what follows it shared by both routes rather than repeated.

### The Kinds

One definition, `Web/DownloadKinds.Of` (`DownloadKind`), a pure function of the file's path — its extension, and for the GIF video the folder it was
downloaded into:

| Kind | Files |
|---|---|
| GIF video | A video file directly in a GIPHY folder (`GiphyFiles.Folder`, `GiphyFiles.FavoritesFolder`) — a GIPHY GIF's MP4; tested first |
| Video | `VideoFrames.IsVideoFile` |
| Animated GIF | `.gif` — a GIPHY sticker among them |
| Image | The still image extensions (`ContentExtractor`'s list, `.gif` excepted) |
| Audio | `SoundtrackFile.AudioExtensions`, plus `.ogg` and `.opus` |
| None | Anything else: the item greyed |

---

## The ⚙ Submenu

- **A submenu of the ⚙ menu's 🌍 Online services**, *Download folders* (📥), beside GIPHY, X account and Download
  history — RULES.md § Settings Menu: a new entry goes into the submenu of its subject, never on the first level
  *(revised 2026-11-23, see Iteration 5)*.
- One entry per kind, the five of them — its icon, its name, its folder after it (`Video — D:\Media\Videos`), *Not set* when none.
- Clicked: the folder picker, opened on the current folder; OK keeps the new one.
- Each kind's entry opens **Choose folder…** — the folder picker, on the folder kept or where every save dialog opens —
  and **Forget folder**, greyed while none is kept, so the next save asks again.
- Kept as one `DownloadFolders` object in `settings.json`, keyed by the kind's name (`AppSettings.DownloadFolder`,
  `SaveDownloadFolder`).

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| The kind of a file — GIF video (an MP4 in a GIPHY folder), video, animated GIF, still image, audio, none — case-insensitive | `tests/ImageGridFusion.Tests/Web/DownloadKindTests.cs` | Create |
| A kind's folder written then read back through `AppSettings`, a cleared one read as unset | `tests/ImageGridFusion.Tests/Web/DownloadKindTests.cs` | Create |
| The numbered name when the folder already holds the name — `name (2).mp4`, then `(3)`… | `tests/ImageGridFusion.Tests/Web/DownloadKindTests.cs` | Create |

---

## Open Questions

- [x] ~~A GIPHY GIF result is downloaded as an **MP4**: does it go to the Video folder (by its file) or the Animated GIF
      folder (by what it is)?~~ → A fifth kind, **GIF video**, with its own folder
- [x] ~~The first time, is the folder asked with a **folder picker**, or with the usual **Save As dialog**, its folder
      then kept?~~ → A folder picker
- [x] ~~The target folder already holds a file of that name: a numbered name (`name (2).mp4`), overwrite, or ask?~~ →
      A numbered name, nothing overwritten
- [x] ~~Where does the ⚙ submenu go: under 📁 *File explorer*, 🌍 *Online services* (both from the regrouping, not
      implemented yet), or a submenu of its own at the root?~~ → A submenu of its own at the root
      *(revised 2026-11-23, see Iteration 5)*: under 🌍 Online services
- [x] ~~A kept folder deleted or unreachable since (a drive gone): ask again, or create it again?~~ → Asked again
- [x] ~~A downloaded file of none of the four kinds (a PDF, a text…): the item hidden, greyed, or falling back to
      Save…?~~ → Greyed, its tooltip saying why
- [x] ~~The item's label: fixed (*Save to default folder*), or naming the target (*Save to Videos*, the folder's name)?~~
      → Naming the target; *Save to default folder…* while unset
- [x] ~~A keyboard shortcut for it — e.g. on the URL zone — or none?~~ → None: the context menus only

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-21

Initial design from the request and the scoping answers: the item wherever Save… is, four kinds (video, image,
animated GIF, audio) each with its folder in `settings.json`, asked the first time, changed from a ⚙ submenu; the
copy and its aftermath (index, cell adoption, status line) shared with Save…. Eight questions open.

### Iteration 2 — 2026-11-21

First answers: a folder picker the first time, a numbered name when the name is taken, the ⚙ submenu at the root.
The GIPHY GIF's folder answered « GifVideo » — read as a possible fifth kind, its clarification asked.

### Iteration 3 — 2026-11-21

« GifVideo » confirmed: a **fifth kind**, the GIF video — a video file directly in a GIPHY folder — with its own
folder, tested before Video. A kept folder gone is asked again; a file of no kind greys the item with its reason; the
label names the target folder. The keyboard shortcut stays open.

### Iteration 4 — 2026-11-21

No keyboard shortcut: the item lives in the context menus only. Every question answered.

### Iteration 5 — 2026-11-23

Two changes landed on `main` meanwhile: the ⚙ menu's regrouping, with RULES.md § Settings Menu forbidding a new entry
on the first level, and the download history, whose Downloads view tiles have *Save…*. The *Download folders* submenu
moves under 🌍 **Online services** (user's answer); the Downloads view is among the places offering the item, as the
scope already said.

### Iteration 6 — 2026-11-23 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree on `feature/save-to-default-folder`.

### Iteration 7 — 2026-11-23 — 🧭 Implementation choices

No project rule broken. Choices the design left open:

- **Audio adds `.ogg` and `.opus`** to `SoundtrackFile.AudioExtensions`: yt-dlp gives them for an audio-only source.
- **The settings**: one `DownloadFolders` object in `settings.json`, keyed by the kind's name; its reading and writing
  are pure helpers (`AppSettings.DownloadFolderIn`, `WithDownloadFolder`), so the tests never touch the real file — the
  AppSettings tests live in `Web/DownloadKindTests.cs`, no `AppSettingsTests.cs` exists.
- **The ⚙ submenu**: each kind's entry, `Videos — D:\Media\Videos` or `— not set`, opens **Choose folder…** and
  **Forget folder** (greyed while none is kept); its icons 🎬 🎞 shared with the app, 📼 🖼 🎵 its own, 📥 for the submenu
  and the entry.
- **The picker** opens on the folder kept, else on `FileExplorerPanel.SaveFolder`, a New folder button shown. A folder
  chosen whose saving fails still serves that save, the status line saying it was not kept.
- **The label** shows the folder's own name (`Save to Videos`), its full path in the tooltip; a drive root shows whole.
- **The cell's entry** is greyed while exporting, as its Save… is.
- **Tile menus**: the entry follows Save…'s visibility and greying (a GIPHY result not downloaded, a Downloads tile whose
  file is gone, each with Save…'s tooltip).

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 6 | 2026-11-23 | `Web/DownloadKind.cs`, `AppSettings`, `FileExplorerPanel.Save.cs`, `UrlZone`, `MainForm` cell menu, `MainForm.DownloadFolders.cs`, icons, 20 texts EN / FR |
| Unit tests | 6 | 2026-11-23 | `Web/DownloadKindTests.cs`, 10 tests; with `DownloadedContentTests`, 16 passed |
| RULES.md § Save Dialogs, § App Settings | 6 | 2026-11-23 | § Save Dialogs: a Save to <folder> bullet; § App Settings unchanged — nothing new there |
| GLOSSARY (EN / FR) | 6 | 2026-11-23 | *Default download folder* |
| README (EN / FR) | 6 | 2026-11-23 | File explorer: *Save to a default folder* after *Save… a downloaded content* |
| SHORTCUTS (EN / FR) | — | — | Not concerned: no shortcut |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Where does the new item appear? | Wherever Save… is: the URL zone, GIPHY results, a downloaded cell, the future Downloads view | 2026-11-21 |
| 2 | Which kinds have their own default folder? | Video, image, animated GIF, audio | 2026-11-21 |
| 3 | How is a default folder changed once chosen? | A submenu of the ⚙ menu | 2026-11-21 |
| 4 | Straightforward or tricky? | Straightforward — one scout pass | 2026-11-21 |
| 5 | Where are the default folders kept? | In `settings.json` (user's message) | 2026-11-21 |
| 6 | A GIPHY GIF (an MP4 file): Video or Animated GIF folder? | « GifVideo » — clarified by #14 | 2026-11-21 |
| 7 | First time: folder picker or Save As dialog? | A folder picker | 2026-11-21 |
| 8 | A file of that name already there? | A numbered name, `name (2).mp4` | 2026-11-21 |
| 9 | Where does the ⚙ submenu go? | A submenu of its own at the root | 2026-11-21 |
| 10 | A kept folder gone? | Asked again with the folder picker | 2026-11-21 |
| 11 | A file of none of the four kinds? | The item greyed, its tooltip saying why | 2026-11-21 |
| 12 | The item's label? | Naming the target folder; *Save to default folder…* while unset | 2026-11-21 |
| 13 | A keyboard shortcut? | None | 2026-11-21 |
| 14 | « GifVideo »: a fifth kind, a GIF delivered as a video, with its own folder? | Yes, a fifth folder | 2026-11-21 |
| 15 | RULES.md § Settings Menu now forbids the ⚙ menu's first level: where do the download folders go? | Under 🌍 Online services | 2026-11-23 |

---

*Last updated: 2026-11-23*
