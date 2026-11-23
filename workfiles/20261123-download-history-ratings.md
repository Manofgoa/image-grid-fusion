# Download History Ratings

> Working document — the Downloads view shows, without hovering, what the URL zone's origin line said of each media:
> its rating and whether it needed the X account.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The URL zone shows, under a ready media's caption, its **origin line** (`UI/UrlOriginLine`): 🔞 `Sensitive`, 🔞 `13+`,
🔐 `Via X account` — built from `UrlCaption.Origin(rating, withAccount)`. The **download history** already records both
facts on each entry (`DownloadEntry.Rating`, `DownloadEntry.WithAccount`), but the **Downloads view** only writes them
into the tile's tooltip (`DownloadEntry.Tip`): a sensitive media or one loaded through the account cannot be told apart
at a glance.

Goal: show them on the tiles and in the Details rows of the Downloads view. Display only — no filter, no sort.

Relevant code:

| Where | What |
|---|---|
| `Web/DownloadHistory.cs` — `DownloadEntry` | `Rating`, `WithAccount`, `Tip` |
| `UI/UrlCaption.cs` — `Origin` | The parts — icon, short text, tooltip — one definition, shared with the URL zone |
| `UI/UrlOriginLine.cs` | How the URL zone draws them: the icon in full color, then the short text |
| `UI/ThumbnailGrid.cs` — the tile paint (heart ~1395, ★ FX badge `PaintPresetBadge`, ☁ `PaintCloudBadge`, `PaintCornerLabel`) and the Details row (~1040) | Where the tiles and rows are drawn |
| `UI/FileExplorerPanel.Downloads.cs` — `ExplorerRow(..., Download: entry)` | The Downloads view's rows |
| `UI/UiIcons.cs` — `ContentRating` (🔞), `XSignIn` (🔐) | The icons |

---

## Tiles (Thumbnails display)

- **Origin badges** at the thumbnail's **top-left corner** — the heart's place, free on a download tile (it is never
  hearted) — one **medallion per origin part**, the heart's size and look (white disc, `ControlDark` outline), side by
  side from the left: 🔞 first, then 🔐, in `UrlCaption.Origin`'s order.
- **The icon in full color**: the part's `UiIcon` drawn as a bitmap (`UiIcon.At(size)`), never `TextRenderer` — GDI draws
  an emoji in one color (RULES.md § Icons). Its size fits inside the medallion.
- **The age**: see Open Questions.
- One source: the parts come from `UrlCaption.Origin(entry.Rating, entry.WithAccount)` — a new origin part shows on the
  tiles by itself.
- Drawn for a row holding a `Download` only, whether its file is still there or faded (the badges stay legible on a
  faded tile, not faded).
- The tooltip is unchanged: it already gives each part's long wording.

## Details Rows

- The line under the name — empty for a download row today — holds the **origin parts as the URL zone's line draws
  them**: each its icon in full color at the small line's height, then its short text in `GrayText`, separated like the
  origin line (`UrlCaption.Separator`), cut with `…` when narrow.
- No change to the name line nor the size.

## Out of Scope

- Filtering or sorting on the rating or the account (asked 2026-11-23: display only).
- The search view, the favorites, GIPHY: unchanged.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| The badges of a download row are `UrlCaption.Origin`'s parts, in its order — none without rating nor account; 🔞 alone; 🔐 alone; both, 🔞 first | `tests/ImageGridFusion.Tests/Web/DownloadHistoryTests.cs` (or a new `UI/UrlCaptionTests.cs` if the helper lands in `UrlCaption`) | Update / create |
| A row without `Download` has no origin badge | same | Update / create |

The painting itself is not unit-tested (GDI drawing); checked by hand at the delivery launch.

---

## Open Questions

- [ ] On the thumbnail, does the 🔞 medallion say the **age** (`13+`, `18+`) — and how — or is the age left to the
      tooltip and the Details row?

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-23

Initial design, from the scoping answers: origin badges — full-color emoji medallions — at the top-left corner of the
download tiles; the origin parts with their short texts on the Details row's second line; display only. One question
left: whether the thumbnail shows the age.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| README | | | |
| RULES.md § Download History | | | |
| GLOSSARY (Downloads view) | | | |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Where to show the rating and the X account on the Downloads view's tiles? | Badges on the thumbnail | 2026-11-23 |
| 2 | And in the Details view? | Icons + short text | 2026-11-23 |
| 3 | Filter or sort on them too? | No, display only | 2026-11-23 |
| 4 | Depth of the subject? | Straightforward | 2026-11-23 |
| 5 | Does the 🔞 medallion on the thumbnail say the age? | | 2026-11-23 |

---

*Last updated: 2026-11-23*
