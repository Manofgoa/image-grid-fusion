# Engines Memory and Unload

> Working document — the app's memory and the ONNX engines loaded shown in a ⚙ submenu and a readout of the bottom
> bar, and an **Unload engines** action releasing every ONNX session.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The user asked whether the ONNX models are loaded at start-up or on demand, wanting them on demand, the memory shown
somewhere in the app and a menu item unloading them.

The analysis (below) shows they are **already loaded on demand**; what is missing is **seeing** what they hold and
**releasing** them by hand. The work:

- a **registry of the engines loaded** (`Imaging/LoadedEngines`), filled by every ONNX session holder;
- a **Memory** submenu in the ⚙ menu: the app's memory, the engines loaded with their estimate, **Unload engines**;
- a **memory readout** in the bottom bar, always shown, opening that submenu when clicked;
- **Unload engines**: every ONNX session released, the indexing passes running stopped, then started again.

---

## Current Loading (analysis)

Nothing ONNX is loaded at start-up. Each engine creates its sessions when first needed:

| Engine | Holder | Loaded | Released | Models on disk |
|---|---|---|---|---|
| Cutout (IS-Net, MobileSAM encoder, two decoders) | `UI/CutoutService` → `Imaging/CutoutEngine` | Each model at its first use (`??= Load`) | 5 min unused (`CutoutService.ReleaseIdleAsync`), or `ReleaseNowAsync` | 170 + 27 + 16 + 16 MB |
| Upscale (Real-ESRGAN ×2, ×4, compact) | `UI/UpscaleService` → `Imaging/UpscaleEngine` | At an Upscale | 5 min unused, or `ReleaseNowAsync` | 64 / 64 / 5 MB |
| Vision search (SigLIP 2 text model) | `FileExplorerPanel._textEncoder` → `Explorer/TextEncoder` | At the first search needing it | 5 min unused (`ReleaseTextEncoder`), or `force: true` | 270 MB |
| Vision pass (SigLIP 2 vision model) | `FileExplorerPanel.Extract` → `Explorer/VisionEncoder` | At the pass's start, files left only | At the pass's end (`using`) | 90 MB |
| Find similar images | `FileExplorerPanel.EmbedImageAsync` → `VisionEncoder` | For one image | Right after | 90 MB |
| Faces (YuNet, SFace) | `FileExplorerPanel.ExtractFaces` → `Explorer/FaceAnalyzer` | At the pass's start, files left only | At the pass's end | 37 MB |
| Captions (Florence-2, four models) | `FileExplorerPanel.Extract` → `Explorer/Captioner` | At the pass's start, files left only | At the pass's end | 262 MB |
| RapidOCR | `ContentExtractor.StartRapid` → `Explorer/RapidRecognizer` | At the pass's start, files left only | `StopRapid`, at the pass's end | 14 MB |

- **What looks like a start-up load**: with the content search, the face analysis, the visual analysis or the captions
  on and files not done yet, their pass starts right after start-up and loads its model.
- **The ONNX Runtime DLL** stays loaded once loaded (a few tens of MB): it cannot be unloaded cleanly, so Unload engines
  releases the sessions only.
- **Real memory exceeds the files**: only the Cutout and the Upscale turn ONNX Runtime's memory arena off; the others
  keep their working memory while their session is open. ONNX Runtime gives no memory per session.

---

## Loaded Engines Registry

`Imaging/LoadedEngines`, static, thread-safe — the one place that knows which ONNX sessions are open:

- **One kind per engine** (`EngineKind`): Cutout, Upscale, Vision search, Vision, Faces, Captions, RapidOCR — the
  rows of § Current Loading, *Find similar images* counting as Vision.
- **A session registers its model** when created and **unregisters it** when disposed: `LoadedEngines.Open(kind, path)`
  returns an `IDisposable` handle the holder disposes with its session. The handle reads the model file's size once,
  at open. A holder loading its models one by one (the Cutout, the Upscale) registers each model as it loads.
- **RapidOCR** registers its three models (`OcrEngineFiles`) around `RapidOcr`, which loads them itself.
- **The estimate** of an engine is the sum of its models' file sizes, **marked ≈** everywhere it shows: what the weights
  take, never the working memory.
- `LoadedEngines.Snapshot()` gives the kinds open, each with its estimate, in the table's order; `Changed` is raised on
  every open and close (from any thread — the UI marshals it).
- A new ONNX session holder registers there too: RULES.md gains the rule.

---

## Memory Readout (bottom bar)

- **Where**: in the output buttons' row, just left of the output readout (`MainForm.OutputReadout.cs`), a flat
  borderless `Button` — its icon before its text, and clickable —, `UI/MainForm.Memory.cs`.
- **Text**: `🧠 1.2 GB · engines ≈ 499 MB` (`🧠 1,2 Go · moteurs ≈ 499 Mo` in French), the sizes through `FileSizes.Text`
  (one decimal below 10 of a unit). With no engine loaded: `🧠 1.2 GB · no engine` (`🧠 1,2 Go · aucun moteur`), the
  same shape. The 🧠 is the `UiIcons.Memory` icon drawn before the text (RULES.md § Icons: a full-color emoji, never a
  glyph in the label's text).
- **The app's memory** is the process's **private bytes** (`Process.PrivateMemorySize64`, after `Refresh`), as the
  export's memory probe reads them.
- **Refreshed** every 2 s by its own timer, and at once on `LoadedEngines.Changed`; its minimum width set from the
  widest figure, so the controls beside it stay put (as the output readout does).
- **Tooltip**: the app's memory, then one line per engine loaded with its estimate, then why the figures are estimates
  (the model files, not the working memory; the ONNX Runtime DLL not counted).
- **Clicked**: opens a menu of its own above the readout, holding the same entries as the ⚙ menu's **Memory** submenu
  (§ below): two sets of entries, `MemoryEntries`, each kept and refreshed as its menu opens.
- **No alert**: one color whatever the figure.

---

## Memory Submenu (⚙ menu)

- **Place**: its own group, after the visual analysis's group and before *Component updates…*, separators around it.
- **Item**: `🧠 Memory ▸` (*Mémoire*), `UiIcons.Memory`.
- **Its drop-down**, its entries kept — never created as it opens, so the ⚙ menu draws their icons — and refreshed on
  `DropDownOpening`:

  ```
  App: 1.24 GB                 (greyed caption)
  Engines loaded:              (greyed caption)
    Cutout ≈ 229 MB            (greyed value)
    Vision search ≈ 270 MB     (greyed value)
  ───────────────
  ⏏️ Unload engines
  ```

  - No engine loaded: `No engine loaded` greyed in place of the list, **Unload engines** disabled.
  - The captions and values take no icon (RULES.md § Icons); **Unload engines** takes `UiIcons.UnloadEngines`.
- The same drop-down opened from the readout (§ above).

---

## Unload Engines

`MainForm.UnloadEnginesAsync`, the route of the item:

1. The figure before: `LoadedEngines.Snapshot()`'s total; and the **secondary source's run** going on, if any — its
   source and its scope (`_sourceRun`, the scope its 🔄 gave).
2. **Released**, as before a component swap (`IComponentsHost.ReleaseAsync`): `FileExplorerPanel.SuspendEngines` — the
   passes stopped, the text model released — then `CutoutService.ReleaseNowAsync` and `UpscaleService.ReleaseNowAsync`,
   each waiting for the computation running to end (a cut-out; an Upscale runs in its modal window, so the menu cannot
   be reached meanwhile).
3. **Collected**: one forced garbage collection, the large object heap compacted
   (`GCSettings.LargeObjectHeapCompactionMode = CompactOnce`, then `GC.Collect`), so the tensors' arrays are given back
   and the readout shows the drop at once.
4. **Started again**: `FileExplorerPanel.EnginesChanged` — the base folder's passes start again, with what is left to
   do — and the secondary source's run noted at step 1 started again on the **same source and scope**
   (`StartSourceRun`), as its 🔄 would, **once the stopped run has ended** (`FileExplorerPanel.ReloadEnginesAsync`
   awaits it), so two workers never read one index; a pass with files left loads its model again at once.
5. **Said** on the status line: `Engines unloaded — ≈ 499 MB released` (`Moteurs déchargés — ≈ 499 Mo libérés`).

- **Locked while exporting**, like the other actions changing the app's state during an export.
- Out of the undo history; not an app setting.
- A pass stopped mid-file leaves that file *not done*: it is read again when the pass starts again (the passes' rule).

---

## Texts (UI Language)

Every new text in `Strings.resx` and `Strings.fr.resx`, French with the glossary's terms (*moteur*, *mémoire*):

| Key | English | French |
|---|---|---|
| `MenuMemory` | Memory | Mémoire |
| `MenuMemoryApp` | App: {0} | Appli : {0} |
| `MenuMemoryEngines` | Engines loaded: | Moteurs chargés : |
| `MenuMemoryEngine` | {0} ≈ {1} | {0} ≈ {1} |
| `MenuMemoryNoEngine` | No engine loaded | Aucun moteur chargé |
| `MenuUnloadEngines` | Unload engines | Décharger les moteurs |
| `MemoryReadout` | {0} · engines ≈ {1} | {0} · moteurs ≈ {1} |
| `MemoryReadoutTip…` | the tooltip's lines | — |
| `StatusEnginesUnloaded` | Engines unloaded — ≈ {0} released | Moteurs déchargés — ≈ {0} libérés |
| `EngineCutout` … `EngineRapidOcr` | Cutout, Upscale, Vision search, Vision, Faces, Captions, RapidOCR | Détourage, Agrandissement, Recherche visuelle, Vision, Visages, Descriptions, RapidOCR |

---

## Documentation

- **RULES.md**: a § *Engine Memory* — the registry, the estimate marked ≈, the readout, Unload engines' route; every new
  ONNX session holder registers in `LoadedEngines`.
- **GLOSSARY.md / GLOSSARY.fr.md**: *Memory readout* (*indicateur de mémoire*), *Unload engines* (*Décharger les moteurs*).
- **README.md / README.fr.md**: one line where the engines are described.
- **SHORTCUTS**: no shortcut added.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| A handle opened registers its kind with its file's size; disposed, it is gone; disposed twice changes nothing | `tests/ImageGridFusion.Tests/LoadedEnginesTests.cs` | Create |
| Two models of one kind sum into one row; the snapshot follows the kinds' order | `tests/ImageGridFusion.Tests/LoadedEnginesTests.cs` | Create |
| `Changed` raised on open and close | `tests/ImageGridFusion.Tests/LoadedEnginesTests.cs` | Create |
| Opens and closes from several threads leave the registry consistent | `tests/ImageGridFusion.Tests/LoadedEnginesTests.cs` | Create |

The engines themselves need their models and ONNX Runtime: not unit tested; the readout and the menu are checked by
hand in the app.

---

## Open Questions

- [x] ~~A **secondary source's run** stopped by Unload engines (`StopExtraction` pauses it): started again on the same
  scope, as the base folder's passes are, or left paused until its next 🔄?~~ → Started again on the same source and
  scope (§ Unload Engines, step 4)
- [x] ~~After the release, a **forced garbage collection** (the large object heap compacted once) so the readout shows the
  drop at once — or let the runtime collect when it wants?~~ → One forced collection, the large object heap compacted
  once (§ Unload Engines, step 3)
- [x] ~~The readout's text with **no engine loaded**: `🧠 1.24 GB · no engine`, or `🧠 1.24 GB` alone?~~ →
  `🧠 1.24 GB · no engine`, the same shape

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-20

The analysis of the session: the ONNX models are already loaded on demand (§ Current Loading). The user's choices: a
⚙ **Memory** submenu plus a readout always shown in the bottom bar, total and engines (`🧠 1.24 GB · engines ≈ 499 MB`),
a click on it opening the submenu, no alert; the app's real memory with an estimate ≈ per engine from its model files;
the passes running stopped then started again; the action named **Unload engines**. Design: a registry of the sessions
open, `LoadedEngines`, filled by every holder; Unload engines reusing the component swap's release route.

### Iteration 2 — 2026-11-20

The three open questions settled by the user: a secondary source's run stopped by the unload is started again on the
same source and scope; one forced garbage collection, the large object heap compacted, follows the release; with no
engine loaded the readout reads `🧠 1.24 GB · no engine`. § Unload Engines and § Memory Readout updated.

### Iteration 3 — 2026-11-20 — ✅ Implemented

The go given: code, unit tests and documentation, in a worktree on `feature/engines-memory-unload`. The scope is the
design sections as they stand.

### Iteration 4 — 2026-11-20 — 🧭 Implementation choices

No project rule broken. Choices the frozen design did not state:

- **The readout is a flat borderless button**, not a label: a `Button` lays its icon before its text, and takes the
  click; its minimum width is measured on the widest figure when the font or the DPI changes.
- **The figures read `1.2 GB`**, not `1.24 GB`: `FileSizes.Text` writes one decimal below 10 of a unit, as everywhere
  in the app.
- **A click opens a menu of its own** with the same entries, rather than the ⚙ submenu's drop-down: an entry's drop-down
  does not open cleanly apart from its menu. Each menu keeps its entries (`MemoryEntries`) and refreshes them as it
  opens: an entry created at that moment would get no icon, the ⚙ menu drawing them as it opens.
- **A secondary source's run is started again once the stopped one has ended**: `FileExplorerPanel` keeps the run's task
  and scope (`_sourceRunTask`, `_sourceRunScope`), and `ReloadEnginesAsync` awaits the stopped run before
  `StartSourceRun` — started at once, the two runs would read the same index together.
- **The garbage collection runs right after the releases**, before the base folder's stopped worker has necessarily
  left its file: its session is released as it leaves, ONNX Runtime's memory given back by the session's own release
  whatever the collection.
- **The status line's figure** is the estimate loaded when the action was clicked.
- **`LoadedEngines` lives in `Imaging`**, beside the cutout and upscale engines; the Explorer's engines import it.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 3, 4 | 2026-11-20 | Registry and its registrations; explorer unload and reload; readout, Memory submenu, Unload engines |
| Unit tests | 3 | 2026-11-20 | `tests/ImageGridFusion.Tests/Imaging/LoadedEnginesTests.cs`, 5 tests passing |
| README | 3 | 2026-11-20 | README (EN + FR) § Components and the ⚙ menu's list; GLOSSARY (EN + FR) two terms; RULES § Engine Memory |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Where to show the memory and the unload action? | The ⚙ submenu plus a readout always shown in the bottom bar | 2026-11-20 |
| 2 | How to measure the memory per engine? | The app's real total, an estimate ≈ per engine from its models' size | 2026-11-20 |
| 3 | An indexing pass running when unloading? | Released, then started again | 2026-11-20 |
| 4 | The action's name? | Unload engines (*Décharger les moteurs*) | 2026-11-20 |
| 5 | What does the bottom bar's readout show? | The total and the engines: `🧠 1.24 GB · engines ≈ 499 MB` | 2026-11-20 |
| 6 | What does a click on the readout do? | Opens the Memory submenu | 2026-11-20 |
| 7 | An alert above a memory threshold? | No | 2026-11-20 |
| 8 | Straightforward or tricky subject? | Straightforward: one scout pass | 2026-11-20 |
| 9 | A secondary source's run stopped by the unload: started again or left paused? | Started again, same source and scope | 2026-11-20 |
| 10 | A forced garbage collection after the release? | Yes, once | 2026-11-20 |
| 11 | The readout's text with no engine loaded? | `🧠 1.24 GB · no engine` | 2026-11-20 |
| 12 | Go for the implementation: scope and where? | Code, unit tests and documentation; in a worktree | 2026-11-20 |

---

*Last updated: 2026-11-20*
