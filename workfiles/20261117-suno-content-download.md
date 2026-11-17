# Suno Content Download

> Working document — the URL zone loads a Suno song's video from its share link.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The URL zone (`UI/UrlZone.cs`, RULES.md § Content From a URL) loads the media behind a URL through one resolver chain,
`Web/UrlResolver`: the X / Twitter post, the direct link to a media, then yt-dlp. A **Suno** song link —
`https://suno.com/s/p9jBzxuwKLCPGNJO`, the example given — loads nothing useful today: **yt-dlp has no Suno extractor**
(none on master; PR yt-dlp/yt-dlp#11456 unmerged; its generic extractor gives a 30 s silent placeholder, per issue
yt-dlp/yt-dlp#10368).

The request: a Suno song link loads the song's **MP4 video** — the cover animated over its sound — which then goes where
any loaded media goes: dragged into a cell, or onto the Soundtrack tab (RULES.md § Global Toolbar, `GlobalDrop`).

No row of `workfiles/TODO-FEATURES.md` matches this request.

---

## Scope

| In | Out |
|---|---|
| Song links: the short share link `suno.com/s/<code>` and the song page `suno.com/song/<uuid>`, with or without `www.` | Playlists, profiles, any other Suno page |
| The song's MP4 video | The MP3 alone, the cover alone, a choice between them (see Open Questions for the no-video case) |
| The media loaded like any other: previewed in the zone, dragged into a cell or onto the Soundtrack | Set as the Soundtrack by itself |

---

## How Suno Answers (scout pass, 2026-11-17)

Observed over plain HTTP with a browser User-Agent, on the example link only:

| Request | Answer |
|---|---|
| `GET https://suno.com/s/<code>` | `307`, `Location: /song/<uuid>?sh=<code>` (relative). Cloudflare in front, no challenge |
| `GET https://suno.com/song/<uuid>?sh=<code>` | `200 text/html`, ~205 KB, server-rendered (Next.js) |
| `https://cdn2.suno.ai/image_large_<uuid>.jpeg` | `200 image/jpeg` — the cover, anonymous |
| `https://cdn1.suno.ai/<uuid>.mp4` / `.mp3` (and `cdn2`) | `403`, *Missing Key-Pair-Id* — CloudFront signed URLs |

The page holds:

- `<title>`: `<song title> by <handle> | Suno`; `og:title`: the title alone; `meta description`:
  `<title> by <display name> (@<handle>). …`; `og:image`: the cover above; `og:type` `music.song`. No `og:video`, no
  `og:audio`.
- In the escaped Next.js JSON (`\"key\":`): `handle`, `display_name`, `is_public`, `is_trashed`, `duration`,
  `video_url`, `audio_url`.
- For the example song: `is_public` **false**, `video_url` **empty**, `audio_url` `…/api/forbidden`.

Deepening (Iteration 3), the example link in a browser and two public songs from *Explore* over plain HTTP:

| Song | Page JSON | Anonymous download |
|---|---|---|
| **Private**, opened by its share link (the example) | `video_url` empty, `audio_url` forbidden | Nothing: the browser itself asks to **sign in** before playing it. The share link's API (`/a/api/share/code/<code>`) only names the song and its sharer |
| **Public** (two tried) | `is_public` true, `video_url` `https://cdn1.suno.ai/<uuid>.mp4`, `audio_url` forbidden, `image_large_url` the cover (not always `image_large_<uuid>`) | The **MP4**: `200` / `206`, `video/mp4`, ~6.7 and 8.5 MB, H.264 + AAC. The **MP3**: `403`, at any address |

So a public song's video is downloadable without an account; its MP3 is not, and a private song gives nothing.

---

## Resolver

A new `Web/SunoResolver`, shaped like the others — a static class, `TryLoadAsync(Uri, IProgress<UrlLoadStep>,
CancellationToken)` returning `UrlLoadResult?`, `null` when the URL is not a Suno song link so the chain moves on:

1. **Recognition** (pure, tested): host `suno.com` or `www.suno.com`, path `/s/<code>` or `/song/<uuid>`.
2. **Page**: `GET` the link through `Downloader.Client` (redirects followed), the uuid read from the final URL's
   `/song/<uuid>`, else from `og:image`'s file name.
3. **Parsing** (pure, tested): the title (`og:title`), the display name and handle (`meta description`, else
   `<title>`'s ` by <handle>`), `video_url` and `is_public` from the page JSON.
4. **Preview**: the cover (`og:image`) reported as a `PosterStep` while the video downloads, as the X post does.
5. **Download**: `video_url` through `Downloader.DownloadAsync` into `UrlDownloads.PathOf(stem, ".mp4")`, reused when
   already there (`XPostResolver`'s pattern).
6. **No video** — `video_url` empty or forbidden: **falls back to the MP3** (`audio_url`) when it can be downloaded,
   into `UrlDownloads.PathOf(stem, ".mp3")`, the cover kept as the zone's preview; it then goes where an audio file
   goes today — the Soundtrack tab, or a cell as an MP3 dropped from the Explorer. Neither downloadable: a
   `UrlLoadException` saying why — a private song, a song with no media.

**Its place in the chain** (`UrlResolver.LoadAsync`): after the X post, **before** `DirectMediaResolver` — a Suno page
is HTML, which the direct resolver refuses, and yt-dlp would then answer with its silent placeholder.

**Its file's name** (RULES.md § Content From a URL › *A downloaded file is named after its source*): `StemOf` gives the
artist's **display name** (else the `@handle`), the song's **title**, then the **uuid's tag** keeping two songs apart —
as an X post's author, text and id — within `UrlDownloads.MaxStemLength`, the title cut first.

**Its errors**: thrown as `UrlLoadException` with a text of `Strings.resx` / `Strings.fr.resx` (RULES.md § UI Language).

---

## Documentation

- RULES.md § Content From a URL: the chain gains the Suno resolver; the naming bullet gains Suno's stem.
- GLOSSARY.md / GLOSSARY.fr.md: the *Resolver* row lists it; the *URL zone* row's list of what it downloads.
- README.md / README.fr.md: wherever the URL zone's sources are listed (checked at implementation).
- The zone's **tooltip** (`CompUrlTitleTip`, both `.resx`) says a Suno song link loads its video; the title's list of
  sites (`CompUrlTitleSources`) is unchanged.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| A short link and a song page are recognised, with or without `www.`; another host, a playlist, a profile are not | `tests/ImageGridFusion.Tests/Web/SunoResolverTests.cs` | Create |
| The uuid is read from the final URL, else from `og:image` | same | Create |
| The title, display name and handle are read from the page's meta tags | same | Create |
| `video_url`, `audio_url` and `is_public` are read from the escaped JSON; an empty or forbidden address is none | same | Create |
| The media chosen: the video when there is one, else the MP3, else none | same | Create |
| The file's stem follows the agreed naming, cut within `MaxStemLength`, its tag kept | same | Create |

---

## Open Questions

- [x] ~~Feasibility: does a **public** song's page give a `video_url` an anonymous request can download, and does a
  private song's **share link** (`?sh=`, the example) open its media — as a browser playing it would show? Not verified
  by the scout pass.~~ → A public song's MP4 downloads anonymously; its MP3 never does; a private song gives nothing,
  its share link included (§ How Suno Answers, Iteration 3)
- [ ] The MP3 fallback cannot work (the MP3 is refused even for a public song): what does a song without a
  downloadable video do — an error saying why, or the cover?
- [x] ~~A song with **no downloadable video** (empty `video_url`, private, forbidden): an error message only, or a
  fallback?~~ → Fall back to the MP3 when it can be downloaded, else an error saying why (§ Resolver, step 6)
- [x] ~~The **file's name**: which parts, in which order?~~ → The artist's display name (else the handle), the title,
  then the uuid's tag (§ Resolver)
- [x] ~~**Suno named** in the zone's title list `(X / Twitter, YouTube, Instagram, TikTok, Reddit…)`, its tooltip, both,
  or neither?~~ → The tooltip only (§ Documentation)

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-17

Scope settled with the user (Q&A 1–4): the MP4 video, loaded like any media, song links only, a simple exploration.
One scout pass over the resolver chain and over Suno's answers: yt-dlp cannot serve it, so a dedicated
`Web/SunoResolver` before the direct resolver, reading the song page's meta tags and JSON. The example song turned out
private, its video address empty and the CDN signed: feasibility on a public song left open.

### Iteration 2 — 2026-11-17

Open questions answered (Q&A 5–8): no video → the MP3 as a fallback, else an error; the file named artist, title,
then id; Suno named in the zone's tooltip only; the feasibility verified now, by a targeted deepening, before the go.

### Iteration 3 — 2026-11-17

Targeted deepening (Q&A 5): the example song is private — even a browser must sign in to play it, its share link
naming the song only; two public songs give their MP4 to an anonymous request (`video_url`, `cdn1.suno.ai/<uuid>.mp4`,
H.264 + AAC), never their MP3 (`403`). The MP3 fallback of Iteration 2 cannot work: asked again (Q&A 9).

### Iteration 4 — 2026-11-17

The user corrects Iteration 3: **both** share links — the example and a second one, `https://suno.com/s/auvT2m8KRYgJ5teS`
(another song, `16442b19-…`, its `video_url` empty, `audio_url` forbidden) — open and **download** in a private browser
window. Not reproduced by the agent: in the built-in browser, signed out, Play, ⋯ and Share all open Suno's sign-in
dialog, and every CDN address of both songs answers `403`. Iteration 3's conclusion on private songs is therefore
**not reliable**: the route the user's download takes is to be identified (Q&A 10) before Q&A 9 is answered.

### Iteration 5 — 2026-11-17

The user found, in the browser's developer tools, the address their private window plays:
`https://d2lwuy8qc234o3.cloudfront.net/1/clip/<uuid>.m4a`. Checked by the agent:

- It is in every song page's JSON, private ones included: `media_urls: [{ url: …/1/clip/<uuid>.m4a, content_type:
  "m4a-opus", delivery: "progressive", encoding: "1.0.0" }]`, beside the empty `video_url` and the forbidden
  `audio_url`.
- An anonymous request gets it for **all three songs** — the two private share links and a public song — `200` /
  `206`, `audio/mp4`, S3 behind CloudFront, the object set to expire on 2026-12-18 (`x-amz-expiration`). Only `.m4a`
  answers there; `.mp3` and `.mp4` give `400`.
- **The bytes are not a playable file**: no MP4 box (`ftyp`, `moov`, `mvhd`) anywhere, uniformly random-looking from
  the first byte, where the public song's MP4 carries its `moov` and `mp4a`. With `encoding: "1.0.0"` and the player
  reading a `blob:` URL, the audio looks **encrypted, decrypted by Suno's player in the browser**.

Decrypting it would mean working around a protection Suno puts on its audio: the agent does not propose it. So the
route stays: a song's **MP4** when its page gives a `video_url` (public songs), else nothing to load (Q&A 9 asked
again, the MP3 fallback being impossible).

### Iteration 6 — 2026-11-17

At the user's offer, the test **signed in** — the user signed in to Suno in the built-in browser; the agent only read.
The user turns out to be the **owner** of both songs. Signed in:

- The song pages still give `video_url` empty and `audio_url` forbidden; the source clip the song covers has an
  `audio_url` (`cdn1.suno.ai/<uuid>.mp3`), which answers `403` to a request without the browser's session.
- **The player reads the same encrypted `…/1/clip/<uuid>.m4a`**, decrypted into a `blob:` URL — signed in or not.
- The only readable route is Suno's own **⋯ › Download**, **locked** for this account (a padlock: a paid plan). Not
  clicked.

So an account adds nothing readable unless its plan unlocks Download; anonymous public MP4s stay the only working route.

### Iteration 7 — 2026-11-17

The user asks whether, rather than a window asking for a login and password, the sign-in could happen in **Chrome** —
the accounts already signed in there kept — Chrome then handing back to `image-grid-fusion://…`. Analysis, nothing
decided:

- That flow (a system browser, then a redirect to the app's own scheme or a loopback port — RFC 8252) needs the
  **service** to offer it: an OAuth client registered for third-party apps, its redirect allowed to the app's address.
  **Suno offers none** (no public API); its Google / Apple / Discord sign-in belong to Suno's own web client and
  redirect to `suno.com` only. The same holds for X.
- Reading the session out of Chrome instead (as yt-dlp's `--cookies-from-browser`) is blocked by Chrome's app-bound
  cookie encryption since version 127, and would hand the app every site's session.
- Worth knowing for a future sign-in window: Google refuses its sign-in inside embedded browsers such as WebView2; Suno's
  phone, Microsoft or Discord sign-in would be the ones to use there.
- Moot for Suno as things stand: an account does not unlock a readable file (Iteration 6).

### Iteration 8 — 2026-11-17

The user points to an online service that gets a song's MP3 from its link, `usesuno.com/tools/downloader/`. Its own
page says how: *decryption and optional conversion complete in your browser* — it fetches the encrypted
`…/1/clip/<uuid>.m4a` (Iteration 5) and decrypts it, then converts it to MP3 or WAV; it states it neither signs in nor
uses Suno's download allowance. That confirms Iteration 5: a readable audio means **decrypting Suno's protected file**,
which the agent does not propose for the app. The route for the app stays the public song's MP4.

---

## Implementation Log

Which delivery steps are done, and in which iteration. A step that does not apply
says so rather than staying blank.

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| README | | | |
| RULES.md, GLOSSARY.md (+ `.fr.md`) | | | |

---

## Q&A Log

Questions asked by the agent during design, with user responses.

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | What should the URL zone load for a Suno song link — the MP4, the MP3, the cover, or a choice? | The MP4 video | 2026-11-17 |
| 2 | Where does the loaded content go? | Like any loaded media: previewed, dragged into a cell or onto the Soundtrack | 2026-11-17 |
| 3 | Which Suno links are recognised? | Songs only (`/s/…`, `/song/<uuid>`); playlists and profiles out | 2026-11-17 |
| 4 | Exploration depth? | Straightforward: a single scout pass | 2026-11-17 |
| 5 | Feasibility on a public song and on a private song's share link: verify now, or at implementation? | Now, a targeted deepening before the go | 2026-11-17 |
| 6 | A song with no downloadable video: an error, or a fallback? | Fall back to the MP3 | 2026-11-17 |
| 7 | The downloaded file's name? | Artist, title, then the id | 2026-11-17 |
| 8 | Suno named in the zone's title list, its tooltip, both, or neither? | The tooltip only | 2026-11-17 |
| 9 | The MP3 is refused even for a public song: what does a song without a downloadable video do? | | |
| 10 | Which button downloads the song in a private window, and which file comes out (MP3, MP4, WAV)? | Found in the developer tools' network requests: `d2lwuy8qc234o3.cloudfront.net/1/clip/<uuid>.m4a` | 2026-11-17 |

---

*Last updated: 2026-11-17*
