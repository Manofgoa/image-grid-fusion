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
- It **closes by itself** once the session cookies are there — `auth_token` and `ct0` for `.x.com`, read through
  `CoreWebView2.CookieManager.GetCookiesAsync("https://x.com")` on each navigation completed — the session then
  saved (§ Session Storage). Closed by the user before, nothing is saved.
- **Its browser profile is throw-away**: the WebView2 user data folder is
  `%TEMP%\ImageGridFusion\x-sign-in\` (kebab-case, its name in a `FolderName` constant), deleted when the window
  closes — the cookies kept only through § Session Storage.
- **WebView2 runtime missing** (`CoreWebView2Environment.GetAvailableBrowserVersionString` throws): the window
  is not opened; a message says the Microsoft Edge WebView2 Runtime is needed, with its download page. It is
  part of Windows 11, so this is a corner case, not a component of the Component updates window.
- New package: **`Microsoft.Web.WebView2`** (WinForms). Its native loader must survive `PublishSingleFile`.

---

## Session Storage

- **`x-account.bin` next to the exe** (its name in a `FileName` constant): the cookies of `.x.com` the sign-in
  gave (name, value, domain, path, expiry, secure, http-only), as JSON **encrypted with DPAPI**
  (`ProtectedData.Protect`, `DataProtectionScope.CurrentUser`) — unreadable by another Windows account or
  machine. Never in the repository (`.gitignore`), never shipped.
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
| A tombstone, or an empty / 404 answer that is **not** a deleted post | **yt-dlp with the account's cookies** | Failed: *This post is shown to signed-in X accounts only* + link **Sign in to X** |
| A post without media | Failed, as today | Same |

- The tombstone becomes an `XPostRefusedException` (new, `UrlLoadException`), caught by `UrlResolver`, which
  then runs yt-dlp **with cookies** when signed in, else rethrows it for the URL zone's sign-in offer.
- **yt-dlp with the account**: `YtDlp.LoadAsync` takes an optional cookies file; its `Arguments` add
  `--cookies <file>`. The file is a **Netscape cookies file** written by `XSession.WriteCookiesFile` into
  `%TEMP%\ImageGridFusion\x-cookies\` just for the run, deleted in a `finally` (yt-dlp writes the jar back at its
  end: the temp copy takes it, `x-account.bin` is never touched by yt-dlp).
- yt-dlp missing → its install offer, as today; the sign-in offered after, if still needed.
- **Signed in and yt-dlp still fails** (session expired, account cannot see the post): failed with yt-dlp's
  message + link **Sign in to X again**.
- After a sign-in from the offer's link, the URL is **loaded again** (as after an install).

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

French: `🔐 Via compte X` / *Téléchargé avec ton compte X — indisponible en anonyme*; `🔞 Sensible` /
*Contenu sensible*; `🔞 13+` / *Déconseillé aux moins de 13 ans*.

- **The rating is shown for every source that gives it**:
  - an X post: the syndication answer's `possibly_sensitive` — read in `XPostResolver`;
  - any site yt-dlp reads — X with the account, YouTube, Reddit… —: its `age_limit`, printed with a new
    `--print before_dl:[igf-rating] %(age_limit)s` line read like the tracks one;
  - a direct link gives none.
- The load returns a **`UrlLoadResult(Path, Rating, WithAccount)`** instead of a bare path, carried to
  `UrlZone.ShowReady` and to `UrlCaption`.
- Like today, the name is cut first to fit, the second line never; the tooltip holds the whole text.
- Not persisted; a newer load replaces it.

---

## ⚙ Menu

An **X account** submenu, beside the GIPHY one:

| Signed out | Signed in |
|---|---|
| **Sign in to X…** (opens the window) | **Signed in to X** (greyed caption) · **Sign out** (deletes `x-account.bin`, after a confirmation) |

Icons per RULES.md § Icons (`UiIcons` fields: 🔐 sign in, 🚪 sign out).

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

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| RULES.md | | | |
| GLOSSARY (EN / FR) | | | |
| README (EN / FR) | | | |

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
