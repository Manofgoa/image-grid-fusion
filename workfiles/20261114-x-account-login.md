# X Account Login

> Working document — signing in to X inside the app, so the URL zone can download the posts X shows to a
> signed-in account only (sensitive content), and telling in the zone when a media needed the account and how
> it is rated.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The URL zone (*Content download*) cannot load
`https://x.com/giorgospolys/status/2120029804577837400`: X marks the post **sensitive content**, shown to a
signed-in account only (a private window shows *"Contenu sensible — Ce post est uniquement disponible dans
l'application X"*).

Diagnosis (2026-11-14):

| Route | Answer for this post |
|---|---|
| Syndication endpoint (`XPostResolver`, `cdn.syndication.twimg.com/tweet-result`) | `{"__typename":"TweetTombstone","tombstone":{}}` — in every `lang`, no reason given |
| yt-dlp as a guest (guest token + GraphQL) | `ERROR: [twitter] …: No video could be found in this tweet` |

And a defect on the way: `XPostResolver.TryLoadAsync` **throws** `CompXPostNotFound` on a tombstone, so the
chain (`UrlResolver.LoadAsync`) never reaches yt-dlp.

Goals:

1. **Sign in to X inside the app** — X's own sign-in page in a WebView2 window; the app keeps the session
   cookies, never the password.
2. **The account as a fallback only**: the public endpoint stays the first route; the account serves the posts
   it refuses.
3. **The URL zone tells**, under the media's name, when it could not be had anonymously, and its **rating**
   when it is known (sensitive…).

Out of scope: any site but X (another site would get its own workfile); X's account used for the posts the
public endpoint gives.

---

## Sign-In Window

- **`UI/XSignInWindow`**: a modal window holding a **WebView2** control on `https://x.com/i/flow/login`. The user
  types their identifier, password and second factor **in X's own page**; the app reads nothing of it.
- It **closes by itself** once X's session cookie, `auth_token`, is there — read through
  `CoreWebView2.CookieManager.GetCookiesAsync("https://x.com")` on each navigation completed **and every second**
  (X signs in inside its page, without always a navigation) — every cookie of `x.com` then kept (§ Session Storage).
  Closed by the user before, nothing is saved.
- **Its browser profile is throw-away**: the WebView2 user data folder is
  `%TEMP%\ImageGridFusion\x-sign-in\` (kebab-case, its name in a `FolderName` constant), deleted once its browser
  process exits (`BrowserProcessExited`), and before each new window — the cookies kept only through § Session Storage.
- **WebView2 runtime missing** (`CoreWebView2Environment.GetAvailableBrowserVersionString` throws): the window
  is not opened; a Yes / No message says the Microsoft Edge WebView2 Runtime is needed, Yes opening its download
  page. It is part of Windows 11, so this is a corner case, not a component of the Component updates window.
- New package: **`Microsoft.Web.WebView2`** 1.0.4314.35 (WinForms); its loader, `WebView2Loader.dll`, lies next to
  the exe. Its targets also reference its **WPF** assembly, whose `WindowsBase` conflicts with WinForms' (MSB3277):
  a `DropWebView2Wpf` target takes that reference out, in the app's project and the tests'.

---

## Session Storage

- **`x-account.bin` next to the exe** (its name in a `FileName` constant): the cookies of `.x.com` the sign-in
  gave (name, value, domain, path, expiry, secure, http-only), as JSON **encrypted with DPAPI**
  (`ProtectedData.Protect`, `DataProtectionScope.CurrentUser`) — unreadable by another Windows account or
  machine. Never in the repository — it lies in `bin\`, which `.gitignore` already leaves out —, never shipped.
- Not a config file of `../CLAUDE.md` § Config Files (no default, not read at start): missing → signed out;
  unreadable (bad DPAPI blob, bad JSON) → treated as signed out, deleted, the status line saying the X session
  was lost.
- **Signed in** = the file holds `auth_token`. No handle shown (the cookies give the user id only; no API call
  for the name).
- Written only by a user's action — signing in, signing out — a `--new-instance` included (like
  `people.json`, `text-styles.json`).
- Out of the undo history.

---

## Resolution Chain

`UrlResolver.LoadAsync` keeps its order — X post, direct link, yt-dlp — with the X post's refusals handled:

| `XPostResolver` gets | Signed in | Signed out |
|---|---|---|
| A post with media | Downloaded as today, anonymously | Same |
| A tombstone (`XPostResolver.IsTombstone`) | **yt-dlp with the account's cookies** | Failed: *X shows this post to signed-in accounts only (sensitive content)* + link **Sign in to X…** |
| An empty or 404 answer | Failed, as today (*Post not found or private*): nothing tells it apart from a deleted post | Same |
| A post without media | Failed, as today | Same |

- The tombstone becomes an `XPostRefusedException` (new, `UrlLoadException`), caught by `UrlResolver`, which
  then runs yt-dlp **with cookies** when signed in, else rethrows it for the URL zone's sign-in offer.
- **yt-dlp with the account**: `YtDlp.LoadAsync` takes an optional cookies file; its `Arguments` add
  `--cookies <file>`. The file is a **Netscape cookies file** written by `XSession.WriteCookiesFile` into
  `%TEMP%\ImageGridFusion\x-cookies\` just for the run, deleted in a `finally` (yt-dlp writes the jar back at its
  end: the temp copy takes it, `x-account.bin` is never touched by yt-dlp).
- yt-dlp missing → its install offer, as today; the sign-in offered after, if still needed.
- **Signed in and yt-dlp still fails** (session expired, account cannot see the post): failed with yt-dlp's
  message + link **Sign in to X again…** — unless a companion is missing, its own offer kept then.
- After a sign-in from the offer's link, the URL is **loaded again**.

---

## URL Zone Caption

Under the media's name, a **second line** of the caption tells how it was had (user request, 2026-11-14) —
**short**, its long wording in the caption's **tooltip**:

| Known | Second line | Tooltip line |
|---|---|---|
| Downloaded with the X account | `🔐 Via X account` | `Downloaded with your X account — not available anonymously` |
| Rated sensitive (`age_limit` ≥ 18, or X's `possibly_sensitive`) | `🔞 Sensitive` | `Sensitive content` |
| Rated for an age under 18 (`age_limit` 1–17) | `🔞 13+` (its age) | `Rated for ages 13 and over` |
| Rating and account both | `🔞 Sensitive · 🔐 Via X account` | Both lines |
| Neither | No second line (the caption as today) | — |

French — the app's UI says *vous*: `🔐 Via compte X` / *Téléchargé avec votre compte X — indisponible en anonyme*; `🔞 Sensible` /
*Contenu sensible*; `🔞 13+` / *Déconseillé aux moins de 13 ans*.

- **The rating is shown for every source that gives it**:
  - an X post: the syndication answer's `possibly_sensitive` — read in `XPostResolver`;
  - any site yt-dlp reads — X with the account, YouTube, Reddit… —: its `age_limit`, printed with a new
    `--print before_dl:[igf-rating] %(age_limit)s` line read like the tracks one;
  - a direct link gives none.
- The load returns a **`UrlLoadResult(Path, Rating, WithAccount)`** instead of a bare path, carried to
  `UrlZone.ShowReady` and to `UrlCaption.Origin`, which gives the line and its tooltip wording.
- The caption stays **one line**, the name cut first to fit, as today. The second line is **a control of its own**,
  `UI/UrlOriginLine`, under it, hidden when nothing is known: each part a **full-color icon** (`UiIcons.ContentRating`
  🔞, `UiIcons.XSignIn` 🔐) then its short text — `Sensitive`, `13+`, `Via X account` —, its last text cut with `…`
  when narrow, its tooltip the long wording, one part a line (see Iteration 5).
- Not persisted; a newer load replaces it.

---

## ⚙ Menu

An **X account** submenu, beside the GIPHY one:

| Signed out | Signed in |
|---|---|
| **Sign in to X…** (opens the window) | **Signed in to X** (greyed caption) · **Sign out** (deletes `x-account.bin`, after a confirmation) |

Icons per RULES.md § Icons (`UiIcons` fields: 👤 `XAccount` the submenu, 🔐 `XSignIn`, 🚪 `XSignOut`); the code in
`UI/MainForm.XAccount.cs`, the submenu synced as the ⚙ menu opens (`SyncXAccount`).

---

## Docs and Rules

- `RULES.md` § Content From a URL: the X account fallback, the session file, the cookies file per run, the
  second caption line.
- `GLOSSARY.md` / `GLOSSARY.fr.md`: **X account** (*compte X*); the **URL zone** row gains the second line.
- `README.md` / `README.fr.md`: the URL zone's section mentions signing in for sensitive posts.
- `Strings.resx` / `Strings.fr.resx`: every new text, both files.
- `SHORTCUTS.md`: nothing (no new key).

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| A tombstone answer raises `XPostRefusedException`, not `CompXPostNotFound` | `tests/ImageGridFusion.Tests/Web/XPostResolverTests.cs` | Update |
| `possibly_sensitive: true` gives a sensitive rating | `tests/ImageGridFusion.Tests/Web/XPostResolverTests.cs` | Update |
| `YtDlp` arguments hold `--cookies <file>` with a cookies file, none without | `tests/ImageGridFusion.Tests/Web/YtDlpTests.cs` | Update |
| The `[igf-rating]` line: `18` → sensitive, `0` / `NA` → unknown or not sensitive | `tests/ImageGridFusion.Tests/Web/YtDlpTests.cs` | Update |
| The Netscape cookies file: header, one tab-separated line per cookie, `#HttpOnly_` prefix, expiry in seconds | `tests/ImageGridFusion.Tests/Web/XSessionTests.cs` | Create |
| The session round-trips through DPAPI; a corrupt file reads as signed out | `tests/ImageGridFusion.Tests/Web/XSessionTests.cs` | Create |
| The caption's second line and its tooltip: account, sensitive, an age (`13+`), both, none; the name cut first | `tests/ImageGridFusion.Tests/UI/UrlZoneCaptionTests.cs` | Update |

The sign-in window itself (WebView2, X's page) is checked by hand.

---

## Open Questions

- [x] ~~The second line's wording and icons?~~ → Short (`🔞 Sensitive · 🔐 Via X account`), the long wording in
  the caption's tooltip
- [x] ~~The rating shown for every source where it is known, or for X posts only?~~ → Every source that gives it
- [x] ~~When the post is refused and you are signed out: link only, or the window at once?~~ → The **Sign in to X**
  link only
- [ ] (Found during the run, out of scope) After yt-dlp or its companions are installed from the zone's link, should
  the URL be loaded again by itself, as the zone's texts say?

---

## Design Iterations

### Iteration 1 — 2026-11-14

Initial design from the diagnosis and the scoping batch:

- Sign-in in the ⚙ menu **and** offered on a refusal (Q1); the account used **as a fallback only** (Q2); **X
  only** (Q3); a simple subject (Q4).
- WebView2 window on X's own sign-in page, closing once `auth_token` / `ct0` are there; throw-away profile in
  `%TEMP%`; cookies kept DPAPI-encrypted in `x-account.bin` next to the exe.
- Tombstone → `XPostRefusedException` → yt-dlp with a per-run Netscape cookies file when signed in, else the
  sign-in offer.
- User request (mid-design, 2026-11-14): under the media's name, say when it could not be had anonymously, and
  its rating when known → § URL Zone Caption, a second caption line; the load returns a `UrlLoadResult`.

### Iteration 2 — 2026-11-14

Open questions answered (Q&A 6–8):

- The second line is **short** — `🔞 Sensitive`, `🔐 Via X account` — its long wording in the caption's tooltip.
- The rating shows for **every source that gives it**: X's `possibly_sensitive`, yt-dlp's `age_limit` on any site.
  An `age_limit` of 1–17 shows as its age (`🔞 13+`), 18 and over as *Sensitive*.
- Signed out on a refusal: the zone's **Sign in to X** link only, no window opened by itself.

### Iteration 3 — 2026-11-14 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree (`feature/x-account-login`).

### Iteration 4 — 2026-11-14 — 🧭 Implementation choices

No project rule broken. Choices the frozen design did not state, or stated otherwise:

- **Tombstone only** is a refusal: an empty or 404 answer stays *Post not found or private* — nothing tells it apart
  from a deleted post (the design said "an empty / 404 answer that is not a deleted post").
- **French in *vous***, as the rest of the app's French UI (the design's French wording said *ton*).
- **The sign-in window also polls the cookies every second**: X signs in inside its single-page app, without always a
  navigation; it closes on `auth_token` alone and keeps every cookie of `x.com`.
- **The browser profile** is deleted when the WebView2 browser process exits, and again before a new window.
- **WebView2 1.0.4314.35**, the latest stable at run time; its **WPF reference taken out** (`DropWebView2Wpf`) in the app
  and the tests, its `WindowsBase` conflicting with WinForms' (MSB3277).
- **Runtime missing**: a Yes / No message, Yes opening Microsoft's WebView2 page.
- **yt-dlp failing with the account while a companion is missing** keeps the companions' offer rather than *Sign in again*.
- **Icons**: 👤 the submenu, 🔐 Sign in, 🚪 Sign out.
- **`.gitignore` untouched**: `x-account.bin` lies in `bin\`, already left out.
- **Seen, not done** (out of the frozen scope): after the yt-dlp install offer, the URL is **not** loaded again by
  itself, although the zone's comments and the companions' need text say so — only the new sign-in offer reloads it.
  Offered as an open question.

### Iteration 5 — 2026-11-14 — ⚙️ Post-implementation — Second line cut, emojis in one color

User feedback (screenshot): the caption reads `… · 18.7 MB · 720×1280 ·` / `7:32 🔞 Sensitive · 🔐 Via…` — the name gone,
the details split over the two lines, the second line cut, its emojis in one color.

Causes: both lines were one `LinkLabel` in a band of about two lines. `UrlCaption.Fit` measured the wider of the two
lines — the second — so it cut the name down to `…`; the label then wrapped the first line's tail onto the second
line, and its ellipsis cut what no longer fitted. The label draws with GDI, which draws emojis in one color.

Change:
- **The caption stays one line**, as before this workfile: name, size, dimensions, duration, the name cut first.
- **The second line is a control of its own** (`UI/UrlOriginLine`), under the caption, shown only when something is
  known: each part an **icon** — the `UiIcons` emoji, drawn in full color like every icon of the app (🔞
  `ContentRating`, 🔐 `XSignIn`) — then its short text, the parts separated by ` · `; the last text cut with `…` if the
  zone is too narrow; its tooltip the long wording.
- The short texts lose their emoji, now an icon: `Sensitive`, `13+`, `Via X account` (`Sensible`, `13+`,
  `Via compte X`).

### Iteration 6 — 2026-11-14 — ⚙️ Post-implementation — The caption shrinking to its first size

User feedback (screenshot, *"ça n'apparaît pas"*): the caption still reads `… · 1.9 MB · 576×1024 ·` / `0:24` and covers
the origin line.

Cause, measured in the app (UI Automation, then a stack trace on the caption's `SizeChanged`): at each new text,
WinForms' `Label.AdjustSize` sets a **docked** label back to its first size — 188 × 50 px here, out of a cell of
816 px — until the next layout of its parent. The ready media's caption is set after the last layout, so it stays
narrow: `UrlCaption.Fit` then cuts the name down to `…`, the label wraps what is left, and spills over the origin line.
**Older than this workfile**: the caption was docked from the start; `main` shows the same after a load.

Change: the caption is **anchored on its four sides** in its table cell, never docked — `AdjustSize` leaves a label
anchored on both sides alone, and the cell still stretches it. The origin line takes its own row under it (an
auto-sized row, nothing while hidden). Checked in the app: the caption keeps its 816 px once a media is ready, its
name whole.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 3, 5, 6 | 2026-11-14 | Iteration 6: the caption anchored, not docked; iteration 5: `UrlOriginLine`, the caption one line again, short texts without emoji; WebView2 package; `XSession`, `XSignInWindow`, `MainForm.XAccount`; resolver chain, yt-dlp cookies and rating; caption's second line; texts EN / FR |
| Unit tests | 3, 5 | 2026-11-14 | `XSessionTests` (new), `XPostResolverTests`, `YtDlpTests`, `UrlZoneCaptionTests` — 22 passed; iteration 5: the origin's parts and icons, 7 caption tests passed |
| RULES.md | 3, 5 | 2026-11-14 | § Content From a URL; iteration 5: the origin line, its icons |
| GLOSSARY (EN / FR) | 3 | 2026-11-14 | **X account** row; the URL zone row's second line |
| README (EN / FR) | 3 | 2026-11-14 | **X account — sensitive posts** bullet of the file explorer |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Where is the sign-in, and what happens when a post is refused while signed out? | ⚙ menu + offered on the refusal | 2026-11-14 |
| 2 | When is the account used for X posts? | As a fallback only, for the posts the public endpoint refuses | 2026-11-14 |
| 3 | X only, or a generic sign-in for other yt-dlp sites? | X only | 2026-11-14 |
| 4 | Is the subject simple or tricky / long? | Simple | 2026-11-14 |
| 5 | (User request) Mention under the media's name when it could not be had anonymously, and its rating when known | Added — § URL Zone Caption | 2026-11-14 |
| 6 | Second line's wording and icons? | The short one, the proposed long wording in the tooltip | 2026-11-14 |
| 7 | Rating for every source, or X only? | Every source that gives it | 2026-11-14 |
| 8 | Signed out on a refusal: link only, or open the sign-in window at once? | The **Sign in to X** link | 2026-11-14 |

---

*Last updated: 2026-11-14*
