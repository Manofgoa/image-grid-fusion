# French Explorer Search

> Working document — a French query under 💡 finds the images whose caption, written in English by
> Florence-2, says the same thing: `vin` finds *a bottle of wine*.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The **Caption pass** writes one English sentence per image (Florence-2 base, `<CAPTION>`, English only), into the
**Caption** slot of `files.content`. Under 💡 a query word is matched against it as against any slot
(`ContentIndex.Find`, grades `Seen` / `SeenInside`), letter for letter: `wine` finds *A man in a suit holding a cake
and a bottle of wine.*, `vin` does not.

The **tags** are already bilingual — each concept writes its French and English words into the Tags slot — and the
**similarity tier** reads the query through SigLIP 2's text model, which needs no translation. The caption is the
only English-only text the search reads.

**Goal**: the query is **translated from French to English at search time**, by an offline model, and its English
words are looked for in the caption — and the OCR texts — beside the words typed. The caption itself stays as it is: nothing re-indexed, nothing new shown.

**Out of scope** (decided with the user, Q&A 1–3):

- Translating the caption at indexing time, or showing a French caption — the tooltip (💡) and the Details view keep
  the English sentence.
- The false matches *inside* a word — `vin` found inside *giving*, grade `SeenInside` — stay as they are.
- The name search (🔠), the similarity tier and *Find similar images*.

---

## Where the Query Meets the Caption

What the code does today (explored 2026-11-17):

| Step | Code | What it does |
|---|---|---|
| Query → words | `FileSearch.Words` | Folds the query (`Fold`: accents dropped, lower case), splits it on spaces |
| Per file, per word | `FileSearch.Rank.Of` → `contentOf(entry, word)` | Every query word must be found — in the name or the content (AND) |
| Per word, the content | `ContentIndex.HitOf` → `Find(text, foldedWord)` | The best slot holding the word: sure, joined, weak, then the **seen** slots (Tags, Caption — `ContentPasses.IsSeen`), `Seen` when whole, `SeenInside` otherwise |
| Details view excerpt | `ContentIndex.WordsAround` (same `Find`) | The words around the one found, the query's words highlighted |
| Arrow | `ContentIndex` line ~176 (same `Find`) | Boxes only — the caption has none |

The vocabulary already holds a French ↔ English dictionary: `Explorer/VisionTags.txt` (~1 000 concepts, embedded),
one concept a line, `French words | English words [| prompt]`, several words of a language separated by commas —
`vin | wine`, `vin rouge | red wine`, `cochon d'inde | guinea pig` — plus the user's own `vision-tags.txt` next to the
exe, both read by `VisionTags.Load` (text parsing only, no engine).

---

## Query Translation

Agreed with the user (Q&A 5 and 6).

- **The source is an offline model**, French → English (§ Translation Engine) — not the tags' vocabulary.
- **Matched against the caption and the OCR texts**: the English words are looked for in every content slot but the
  Tags (which hold the French words already) — `vin` finds *a bottle of wine* in the caption and `WINE` read on an
  English label.
- **A match by translation is graded as the word found itself**: `Seen` / `SeenInside` in the caption, `Sure`,
  `Joined` or `Weak` in an OCR text, with its level (whole, word start, inside) — as if `wine` had been typed.
- **Phrases are translated as a whole**: the model reads the query as one text — `pomme de terre` → *potato*,
  `vin rouge` → *red wine* — never word by word.
- **Two queries, a file found by either** (`FileSearch.WithTranslation`): the typed query as today, and its translation
  as a **second query** — its English words folded, taken from the punctuation around them, an apostrophe inside a word
  kept (`FileSearch.TranslatedWords`), **every one of them** found in the file's content text, never mixed with the
  typed words, never in its path. A file found by both keeps its better tier number; a file found by the translation
  alone is ranked as a content match of the English query would be, its whole and word-start counts scaled to the typed
  words' count (rounded down) so the numbers compare. A translation equal to the folded query adds nothing (an English
  query typed, a proper name).
- **Inflection**: left to the model (`vins` → *wines*). An English word of the translation ending in `s` is also looked
  up **without its final `s`** (*wines* → *wine*), the better of the two taken (`FileSearch.FormsOf`): `vins` finds *a
  bottle of wine*. Not after another `s` (*glass*) nor in a word of two letters (*is*). Only on the translation's side —
  the typed words are looked up as typed.
- **The excerpt**: `WordsAround` returns the words around the English word that matched — the form found, the tags not
  read for it (`translated`, `FileExplorerPanel.IsTranslatedWord`) — and the Details view highlights it (`wine`) beside
  the French words typed.
- **Direction**: French → English only, whatever the UI language — an English query already reads the caption.
- **Off the UI thread**: the translation of a query runs in the background, the typed query's results shown at once
  and the translation's merged in when it arrives; a query's translation kept for the session (a small cache by
  folded query), so retyping or paging calls the model once.
- **An app setting of the ⚙ menu**, *French search* (`AppSettings.FrenchSearch`), **off by default**, opt-in like
  *Captions* and beside it: turned on without the translation engine, it opens the Component updates window on its row
  and goes back to off (§ Downloadable Components). Off, the search reads the typed words only. *Forget visual
  analysis…* leaves it alone — it stores nothing.
- **The translation used is shown** after the count on the list's caption line — the search view's caption, the folder
  view's breadcrumb — `3 results · vin → wine`, once it has arrived and while it adds something; the search view's
  caption has a tooltip saying the English words were looked for in the captions and the texts read (the breadcrumb
  keeps its own per-segment tooltips). Nothing shown while the setting is off or 💡 released, before the translation
  arrives, or when it equals the query. Its texts in `Strings.resx` and `Strings.fr.resx`; the ⚙ entry's icon 🌐
  (`UiIcons.Translate`). Code: `UI/FileExplorerPanel.Translation.cs`.

---

## Translation Engine

The model and how it runs — proposed, the user's choice being an offline model (Q&A 5).

- **Opus-MT fr-en** (Helsinki-NLP, MarianMT, CC-BY 4.0), its ONNX export quantized (`Xenova/opus-mt-fr-en`, pinned to
  revision `6b166a18`, about 110 MB): the encoder and the plain decoder — no past cache, the few tokens of a query
  recomputed at each step, 50 to 150 ms a query —, its SentencePiece source model (`source.spm`) and its vocabulary
  (`vocab.json`), the pieces given their ids by the vocabulary (`MarianVocabulary`), EOS 0, the decoder starting from
  the pad token 59513 and never generating it (`OpusMtTranslator`, `GreedyDecoder`), 32 tokens at most. A **component** like the others (§ Downloadable Components): never shipped, registered in
  `ComponentRegistry`, its pinned files and SHA-256 in a `TranslationEngineFiles`, installed from the Component
  updates window into **`translation-engine\` next to the exe** — the component `translation-opus-mt-fr-en`,
  *Translation engine — Opus-MT fr-en*.
- **Runs on the OCR engine's ONNX Runtime**, on the CPU, its row installed with it when missing, like the face and
  vision engines.
- **Tokenized with `Microsoft.ML.Tokenizers`'s `SentencePieceTokenizer`**, already used for SigLIP 2's text model
  (`TextEncoder`); decoded greedily, the way `Captioner` decodes Florence-2, a few tokens for a query.
- **Loaded at the first search needing it, released after 5 minutes unused**, like the text model, on its timer
  (`QueryTranslator.Release`); released at once before an update swaps its files (`FileExplorerPanel.SuspendEngines`,
  through `IComponentsHost.ReleaseAsync`) and when the setting is turned off.
- **Without it**, or with *French search* off, the search works as today, the typed words only.

---

## Documentation

- `RULES.md` § Image Content Analysis: one bullet — the caption is read in French through the query's translation,
  one definition, `QueryTranslation`; a new English-only slot reads it the same way.
- `RULES.md` § Downloadable Components / § Image Content Analysis: the translation engine, never shipped, in
  `translation-engine\`.
- `RULES.md` § Image Content Analysis: the *French search* setting — opt-in, the two queries, the final `s`, the
  translation on the caption line.
- `GLOSSARY.md` / `GLOSSARY.fr.md`: a *Translation engine* row, a *French search* row; the *Caption* row — *found
  under 💡 like the tags, in French too with French search on, the query translated*.
- `README.md` / `README.fr.md`: the sentence on the 💡 search, if it describes the caption's language.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| A content hit for a word found through its translation: `vin` with `wine` → the caption holding `wine` found at `Seen`, an OCR slot holding it at `Sure`, the Tags not read for it | `tests/ImageGridFusion.Tests/Explorer/ContentIndexTranslationTests.cs` | Create |
| `WordsAround` points at the English word matched | `ContentIndexTranslationTests.cs` | Create |
| The two queries: a file found by the translation alone is listed, ranked as the English query would be; a file found by both keeps its better rank; every English word must be found; a translation equal to the query adds nothing | `tests/ImageGridFusion.Tests/Explorer/FileSearchTranslationTests.cs` | Create |
| The final `s`: `wines` from the model finds a caption holding `wine`; a typed `wines` does not | `FileSearchTranslationTests.cs` | Create |
| The translator's decoding loop on a fake model — token ids in, text out, EOS stops it, a length cap — without the real model | `tests/ImageGridFusion.Tests/Explorer/QueryTranslatorTests.cs` | Create |
| The translation cache: a folded query translated once per session | `QueryTranslatorTests.cs` | Create |

---

## Open Questions

Every question the design cannot settle on its own, listed before Iteration 1 —
not only the blocking ones.

- [x] ~~1. The translation's source: the vocabulary's bilingual concepts, an offline FR→EN model, or both?~~ → An
  offline model (§ Translation Engine)
- [x] ~~2. Which slots the English words are looked for in: the Caption only, or the OCR texts too?~~ → The caption
  and the OCR texts
- [x] ~~3. The grade of a match by translation: the same as the word itself, or a grade of its own after?~~ → The
  same as the word itself
- [x] ~~4. Multi-word concepts: translated as a phrase, or single words only?~~ → As a phrase — the model reads the
  whole query
- [x] ~~5. Inflected forms looked up without a final `s` / `x`?~~ → Moot: the model translates the inflected word;
  what remains is Open Question 8
- [x] ~~6. Add a translation-only section to `VisionTags.txt`?~~ → Moot: the vocabulary is not the source
- [x] ~~7. How the translated query combines with the typed one: a second query, or word by word?~~ → A second
  query, a file found by either, every word of one side found
- [x] ~~8. An English plural from the model (*wines*) against a singular in the caption (*wine*)?~~ → Also looked up
  without its final `s`, on the translation's side only
- [x] ~~9. When the translation runs: a ⚙ setting, tied to *Captions*, or whenever the engine is installed?~~ → A ⚙
  setting, *French search*, off by default, its engine offered when turned on
- [x] ~~10. Whether the translation used is shown?~~ → At the end of the caption line, `vin → wine`

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-17

Request: a French search under 💡 finds an image whose indexed caption is in English (`vin` / `wine`, screenshots of
`49h6t7.jpg`). Scoping with the user: translate the **query**, not the caption; the false matches inside a word stay
out; nothing new shown. Exploration: the caption is matched in `ContentIndex.Find` like any seen slot, and
`VisionTags.txt` already holds a French ↔ English dictionary (`vin | wine` among ~1 000 concepts). First design:
§ Query Translation, its open points in § Open Questions.

### Iteration 2 — 2026-11-17

Open Questions 1–4 answered (Q&A 5): the source is an **offline model**, not the vocabulary; the English words are
looked for in the **caption and the OCR texts**; a match by translation is **graded as the word itself**; phrases are
translated **as a whole**. Questions 5 and 6 become moot with the model. § Query Translation rewritten, § Translation
Engine added (Opus-MT fr-en, a component in `translation-engine\`, reusing `SentencePieceTokenizer` and `Captioner`'s
greedy decoding); new Open Questions 7–10 on combining, plurals, activation and display.

### Iteration 3 — 2026-11-20

Open Questions 7–10 answered (Q&A 6): the translation is a **second query**, a file found by either; an English word
of the translation is also looked up **without its final `s`**; the translation runs under an opt-in **⚙ setting**,
*French search*, off by default, its engine offered when turned on; the translation used is **shown** at the end of
the caption line, `vin → wine`. § Query Translation, § Documentation and § Test Impact updated. No question left open.

### Iteration 4 — 2026-11-20 — ✅ Implemented

Go given (Q&A 7): code, unit tests and documentation, in a worktree (`feature/french-explorer-search`). The design
above is frozen as the run's scope.

### Iteration 5 — 2026-11-20 — 🧭 Implementation choices

Choices the run took where the frozen design left them open — no project rule broken:

- **The plain decoder**, not the merged one: `decoder_model_quantized.onnx` takes no past cache, so a step recomputes
  the few tokens of a query — 50 to 150 ms a query on the CPU, checked on the real model (`vin` → *wine*, `pomme de
  terre` → *potato*, `chien sur la plage` → *dog on the beach*, `Macron` → *Macron*). About 110 MB with the encoder.
- **The tier of a translated match**: its whole and word-start counts scaled to the typed words' count, rounded down, so
  its number compares with the typed matches' (`FileSearch.WithTranslation`).
- **The final `s`** is not dropped after another `s` (*glass*) nor from a word of two letters (*is*).
- **The translation's words** are taken from the punctuation around them, an apostrophe inside a word kept (*cat's*).
- **The tooltip** is the search view's caption's only: the folder view's breadcrumb keeps its own per-segment tooltips.
- **Turned off**, the setting releases the engine at once; the translations stay kept for the session.
- **The ⚙ entry** sits after *Captions*, its icon 🌐; the component is `translation-opus-mt-fr-en`.
- **RULES.md**: one bullet in § Image Content Analysis; § Downloadable Components needed none — its rules are generic.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 4 | 2026-11-20 | Engine (`TranslationEngineFiles`, `OpusMtTranslator`, `QueryTranslator`), search (`FileSearch.WithTranslation`, `ContentIndex`'s `translated`), ⚙ setting and caption line (`FileExplorerPanel.Translation.cs`) |
| Unit tests | 4 | 2026-11-20 | `QueryTranslatorTests`, `ContentIndexTranslationTests`, `FileSearchTranslationTests` — 15 tests, passing |
| README | 4 | 2026-11-20 | `README.md` / `README.fr.md` § What the images show |
| RULES.md, GLOSSARY | 4 | 2026-11-20 | RULES.md § Image Content Analysis; GLOSSARY *French search*, *Translation engine*, *Caption* (EN and FR) |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | How to bridge the languages: translate the caption at indexing, a dictionary from the vocabulary, or translate the query? | Translate the query | 2026-11-17 |
| 2 | Treat the false matches inside a word (`vin` in *giving*, `SeenInside`) here? | No, out of scope | 2026-11-17 |
| 3 | Show a French caption (tooltip, Details view) when the UI is French? | No, search only | 2026-11-17 |
| 4 | Straightforward or tricky to explore? | Straightforward — a single scout pass | 2026-11-17 |
| 5 | Open Questions 1–4: the translation's source, the slots read, the grade, phrases | An offline model; the caption and the OCR texts; graded as the word itself; as a phrase | 2026-11-17 |
| 6 | Open Questions 7–10: combining, plurals, activation, display | Two queries; also without the final `s`; a ⚙ setting, off by default; shown on the caption line | 2026-11-20 |
| 7 | Go: scope and where | Code, unit tests and documentation; a worktree | 2026-11-20 |

---

*Last updated: 2026-11-20*
