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
- Related, not implemented yet: `workfiles/20261120-download-history.md` (a Downloads view whose tiles have
  *Save…*), `workfiles/20261120-settings-menu-semantic-grouping.md` (the ⚙ menu regrouped into submenus).

---

## Scope (agreed 2026-11-21)

- **Wherever Save… is offered** on a downloaded content: the URL zone's preview, a downloaded GIPHY result, a cell
  holding a downloaded file — and the Downloads view's tiles once `20261120-download-history.md` is implemented. The
  new item sits **right after Save…**, with the same enabling (greyed until a GIPHY result is downloaded).
- **Four kinds, four folders**: **Video**, **Image** (a still), **Animated GIF**, **Audio**.
- **Kept in `settings.json`**, through `AppSettings` only (RULES.md § App Settings).
- **Changed from a submenu of the ⚙ menu**: one entry per kind, showing its current folder, to choose it again or
  clear it.

---

## Saving to the Default Folder

- The item copies the file **as downloaded** into its kind's folder, under its **own name** — the same copy as
  Save…, without the dialog.
- **First time for a kind** (no folder kept): the folder is asked, then kept, then the file saved there.
- After the copy, everything Save… does afterwards happens too: the file **added to the index** when it lands under
  the base folder or a secondary source (`AddSavedToIndex`), the **cell adopting** the saved file
  (`SourceImage.AdoptFile`), the **status line** saying where it went.
- One route for every place offering it, beside `SaveDownloadedAsync` in `FileExplorerPanel.Save.cs`; the copy and
  what follows it shared by both routes rather than repeated.

### The Kinds

One definition, a pure function of the file's extension:

| Kind | Extensions |
|---|---|
| Video | `VideoFrames.IsVideoFile` |
| Animated GIF | `.gif` |
| Image | The still image extensions (`ContentExtractor`'s list, `.gif` excepted) |
| Audio | `SoundtrackFile.AudioExtensions` |

---

## The ⚙ Submenu

- One entry per kind — its icon, its name, its folder after it (`Video — D:\Media\Videos`), *Not set* when none.
- Clicked: the folder picker, opened on the current folder; OK keeps the new one.
- A way to **clear** a folder, so the next save asks again.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| The kind of a file from its extension — video, animated GIF, still image, audio, none — case-insensitive | `tests/ImageGridFusion.Tests/DownloadKindTests.cs` | Create |
| A kind's folder written then read back through `AppSettings`, a cleared one read as unset | `tests/ImageGridFusion.Tests/AppSettingsTests.cs` (if it exists, else created) | Update / Create |
| The name given when the folder already holds a file of that name (per the answer below) | `tests/ImageGridFusion.Tests/DownloadKindTests.cs` | Create |

---

## Open Questions

- [ ] A GIPHY GIF result is downloaded as an **MP4**: does it go to the Video folder (by its file) or the Animated GIF
      folder (by what it is)?
- [ ] The first time, is the folder asked with a **folder picker**, or with the usual **Save As dialog**, its folder
      then kept?
- [ ] The target folder already holds a file of that name: a numbered name (`name (2).mp4`), overwrite, or ask?
- [ ] Where does the ⚙ submenu go: under 📁 *File explorer*, 🌍 *Online services* (both from the regrouping, not
      implemented yet), or a submenu of its own at the root?
- [ ] A kept folder deleted or unreachable since (a drive gone): ask again, or create it again?
- [ ] A downloaded file of none of the four kinds (a PDF, a text…): the item hidden, greyed, or falling back to
      Save…?
- [ ] The item's label: fixed (*Save to default folder*), or naming the target (*Save to Videos*, the folder's name)?
- [ ] A keyboard shortcut for it — e.g. on the URL zone — or none?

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

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| RULES.md § Save Dialogs, § App Settings | | | |
| GLOSSARY (EN / FR) | | | |
| README (EN / FR) | | | |
| SHORTCUTS (EN / FR) | | | Only if a shortcut is added |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Where does the new item appear? | Wherever Save… is: the URL zone, GIPHY results, a downloaded cell, the future Downloads view | 2026-11-21 |
| 2 | Which kinds have their own default folder? | Video, image, animated GIF, audio | 2026-11-21 |
| 3 | How is a default folder changed once chosen? | A submenu of the ⚙ menu | 2026-11-21 |
| 4 | Straightforward or tricky? | Straightforward — one scout pass | 2026-11-21 |
| 5 | Where are the default folders kept? | In `settings.json` (user's message) | 2026-11-21 |
| 6 | A GIPHY GIF (an MP4 file): Video or Animated GIF folder? | | |
| 7 | First time: folder picker or Save As dialog? | | |
| 8 | A file of that name already there? | | |
| 9 | Where does the ⚙ submenu go? | | |
| 10 | A kept folder gone? | | |
| 11 | A file of none of the four kinds? | | |
| 12 | The item's label? | | |
| 13 | A keyboard shortcut? | | |

---

*Last updated: 2026-11-21*
