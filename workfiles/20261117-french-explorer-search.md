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

Agreed with the user (Q&A 5); the points still open are marked.

- **The source is an offline model**, French → English (§ Translation Engine) — not the tags' vocabulary.
- **Matched against the caption and the OCR texts**: the English words are looked for in every content slot but the
  Tags (which hold the French words already) — `vin` finds *a bottle of wine* in the caption and `WINE` read on an
  English label.
- **A match by translation is graded as the word found itself**: `Seen` / `SeenInside` in the caption, `Sure`,
  `Joined` or `Weak` in an OCR text, with its level (whole, word start, inside) — as if `wine` had been typed.
- **Phrases are translated as a whole**: the model reads the query as one text — `pomme de terre` → *potato*,
  `vin rouge` → *red wine* — never word by word.
- **How the translated query combines with the typed one** *(Open Question 7)*.
- **Inflection**: left to the model (`vins` → *wines*); an English plural matching a singular caption word
  (*wines* / *wine*) is *(Open Question 8)*.
- **The excerpt**: `WordsAround` returns the words around the English word that matched, and the Details view
  highlights it (`wine`), not the French word typed.
- **Direction**: French → English only, whatever the UI language — an English query already reads the caption.
- **Off the UI thread**: the translation of a query runs in the background, the typed query's results shown at once
  and the translation's merged in when it arrives; a query's translation kept for the session (a small cache by
  folded query), so retyping or paging calls the model once.
- **When it is on** *(Open Question 9)*, and **whether the translation used is shown** *(Open Question 10)*.

---

## Translation Engine

The model and how it runs — proposed, the user's choice being an offline model (Q&A 5).

- **Opus-MT fr-en** (Helsinki-NLP, MarianMT, CC-BY 4.0), its ONNX export quantized (`Xenova/opus-mt-fr-en`, about
  100 MB with the decoder merged): an encoder, a decoder, its SentencePiece source model (`source.spm`) and its
  vocabulary (`vocab.json`). A **component** like the others (§ Downloadable Components): never shipped, registered in
  `ComponentRegistry`, its pinned files and SHA-256 in a `TranslationEngineFiles`, installed from the Component
  updates window into **`translation-engine\` next to the exe**.
- **Runs on the OCR engine's ONNX Runtime**, on the CPU, its row installed with it when missing, like the face and
  vision engines.
- **Tokenized with `Microsoft.ML.Tokenizers`'s `SentencePieceTokenizer`**, already used for SigLIP 2's text model
  (`TextEncoder`); decoded greedily, the way `Captioner` decodes Florence-2, a few tokens for a query.
- **Loaded at the first search needing it, released after 5 minutes unused**, like the text model; released by
  `IComponentsHost.ReleaseAsync` before an update swaps its files.
- **Without it**, the search works as today, the typed words only.

---

## Documentation

- `RULES.md` § Image Content Analysis: one bullet — the caption is read in French through the query's translation,
  one definition, `QueryTranslation`; a new English-only slot reads it the same way.
- `RULES.md` § Downloadable Components / § Image Content Analysis: the translation engine, never shipped, in
  `translation-engine\`.
- `GLOSSARY.md` / `GLOSSARY.fr.md`: a *Translation engine* row; the *Caption* row — *found under 💡 like the tags, in
  French too, the query translated*.
- `README.md` / `README.fr.md`: the sentence on the 💡 search, if it describes the caption's language.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| A content hit for a word found through its translation: `vin` with `wine` → the caption holding `wine` found at `Seen`, an OCR slot holding it at `Sure`, the Tags not read for it | `tests/ImageGridFusion.Tests/Explorer/ContentIndexTranslationTests.cs` | Create |
| `WordsAround` points at the English word matched | `ContentIndexTranslationTests.cs` | Create |
| The combination of the typed and translated queries (per Open Question 7): a file found by the translation alone is listed, ranked as the English word would be | `tests/ImageGridFusion.Tests/Explorer/FileSearchTranslationTests.cs` | Create |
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
- [ ] 7. How the translated query combines with the typed one: searched as a second query — a file found by either,
  each word of one side found — or word by word, each French word found itself or through its translation?
- [ ] 8. An English plural from the model (*wines*) against a singular in the caption (*wine*): look the English
  word up without its final `s` too, or as the model gives it?
- [ ] 9. When the translation runs: an app setting of the ⚙ menu (off by default, opt-in like *Captions*, its engine
  offered when turned on), tied to the *Captions* setting, or whenever the engine is installed?
- [ ] 10. Whether the translation used is shown — on the breadcrumb line, `vin → wine` — or nothing shown?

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

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| README | | | |
| RULES.md, GLOSSARY | | | |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | How to bridge the languages: translate the caption at indexing, a dictionary from the vocabulary, or translate the query? | Translate the query | 2026-11-17 |
| 2 | Treat the false matches inside a word (`vin` in *giving*, `SeenInside`) here? | No, out of scope | 2026-11-17 |
| 3 | Show a French caption (tooltip, Details view) when the UI is French? | No, search only | 2026-11-17 |
| 4 | Straightforward or tricky to explore? | Straightforward — a single scout pass | 2026-11-17 |
| 5 | Open Questions 1–4: the translation's source, the slots read, the grade, phrases | An offline model; the caption and the OCR texts; graded as the word itself; as a phrase | 2026-11-17 |
| 6 | Open Questions 7–10: combining, plurals, activation, display | | |

---

*Last updated: 2026-11-17*
