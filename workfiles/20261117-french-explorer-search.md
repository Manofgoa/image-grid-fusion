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

**Goal**: the query is **translated from French to English at search time**, and its English words are looked for in
the caption beside the words typed. The caption itself stays as it is: nothing re-indexed, nothing new shown.

**Out of scope** (decided with the user, Q&A 1–3):

- Translating the caption at indexing time, or showing a French caption — the tooltip (💡) and the Details view keep
  the English sentence.
- The false matches *inside* a word — `vin` found inside *giving*, grade `SeenInside` — stay as they are.
- The name search (🔠), the OCR texts' own language, the similarity tier and *Find similar images*.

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

The proposed design, every point subject to § Open Questions.

- **One translation per query word** (`QueryTranslation`, new, `Explorer/`): the English words a French query word
  stands for. A word with no translation keeps only itself.
- **The source** *(Open Question 1)*: the vocabulary's concepts, the shipped one and the user's — a French word
  folded (`FileSearch.Fold`) equal to a concept's French word gives that concept's English words. Built once from
  `VisionTags.Load`, rebuilt when the user's file changes, available whether **Visual analysis** is on or not (the
  Captions setting is independent of it).
- **Matched against** *(Open Question 2)*: the Caption slot only — the Tags slot holds the French words already.
- **A match by translation** *(Open Question 3)*: graded as the word found itself — `Seen` whole, `SeenInside` inside
  a word — the query word counting as found.
- **Phrases** *(Open Question 4)*: consecutive query words equal to a concept's French phrase (`vin rouge`,
  `pomme de terre`) are translated as a whole.
- **Inflection** *(Open Question 5)*: `vins`, `chevaux` find no concept as they are.
- **The excerpt**: `WordsAround` returns the caption's words around the English word that matched, and the Details
  view highlights it (`wine`), not the French word typed.
- **Direction**: French → English only, whatever the UI language — an English query already reads the caption.

---

## Documentation

- `RULES.md` § Image Content Analysis: one bullet — the caption is read in French through the query's translation,
  one definition, `QueryTranslation`; a new English-only slot reads it the same way.
- `GLOSSARY.md` / `GLOSSARY.fr.md`, the *Caption* row: *found under 💡 like the tags — in French too, the query
  translated through the vocabulary*.
- `README.md` / `README.fr.md`: the sentence on the 💡 search, if it describes the caption's language.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| A French word of the vocabulary gives its English words (`vin` → `wine`), accents and case folded (`Chèvre`, `chevre` → `goat`) | `tests/ImageGridFusion.Tests/Explorer/QueryTranslationTests.cs` | Create |
| A word with no concept gives nothing but itself | `QueryTranslationTests.cs` | Create |
| A concept's several English words are all alternatives; a French word in two concepts gives both | `QueryTranslationTests.cs` | Create |
| A phrase of the query matching a concept's French phrase is translated as a whole (`vin rouge` → `red wine`) — if Open Question 4 keeps it | `QueryTranslationTests.cs` | Create |
| A caption holding `wine` is found by `vin`, at the grade `wine` would get; an OCR slot holding `wine` is not | `tests/ImageGridFusion.Tests/Explorer/ContentIndexTranslationTests.cs` | Create |
| `WordsAround` points at the English word matched | `ContentIndexTranslationTests.cs` | Create |

---

## Open Questions

- [ ] 1. The translation's source: the vocabulary's bilingual concepts (no model, instant, extended by the user's
  `vision-tags.txt`, limited to its ~1 000 concepts), or an offline FR→EN model (Opus-MT, a new component of the
  Component updates window, any word but a model load and a cost per search), or the vocabulary first and the model
  for the rest?
- [ ] 2. Which slots the English words are looked for in: the Caption only, or the OCR texts too (a French query then
  finding an English text read in the image)?
- [ ] 3. The grade of a match by translation: the same as the word found itself, or a grade of its own ranked after
  the caption's own matches?
- [ ] 4. Multi-word concepts (`vin rouge`, `cochon d'inde`, `pomme de terre`): translated as a phrase when the query
  holds it, or single words only?
- [ ] 5. Inflected forms (`vins`, `chevaux`, `bouteilles`): looked up without a final `s` / `x` (and `-aux` → `-al`)
  when the word itself has no concept, or as typed only?
- [ ] 6. Words missing from the vocabulary that captions use often (`bottle`, `suit`, `speech`, `cake`…): add a
  translation-only section to `VisionTags.txt` — never embedded as a tag — or leave the vocabulary as it is?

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
| 5 | Open Questions 1–6 | | |

---

*Last updated: 2026-11-17*
