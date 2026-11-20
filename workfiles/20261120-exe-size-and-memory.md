# Exe Size and Memory

> Working document — a smaller published exe, less memory at rest and under load, a start-up no slower.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

The user asked whether splitting the app into several projects, loaded lazily — a rare effect accepting a few
milliseconds to load its DLL — would make the exe smaller and the app lighter in memory.

Every axis matters (scoping, 2026-11-20): the exe's size, the memory at rest, the memory under heavy use, the
start-up time. Every feature stays **shipped** — nothing new becomes a downloadable component. The distribution
form is **compared** here before the user decides.

**Every option is on** (user, 2026-11-20): the app is optimised for a user with every analysis and feature turned
on. Turning an option off is no reason for an optimisation — nothing here gains only while a feature is off.

The measurements below show that the exe's weight is one assembly the app barely uses — the Windows SDK's WinRT
projection — and that the memory at rest holds the indexes' embeddings in their widest form. Splitting the app into
projects addresses neither (§ Project Split, Rejected).

---

## Measured State (2026-11-20)

### The published exe

`dotnet publish -c Release`, the csproj as it stands: **framework-dependent** (`SelfContained` false — the .NET 10
Desktop Runtime installed on the machine is required), single-file, ReadyToRun.

| Variant | Exe |
|---|---|
| **Current** — framework-dependent, single-file, ReadyToRun | **39.7 MB** |
| Framework-dependent, single-file, IL only (no ReadyToRun) | 31.4 MB |
| Self-contained, single-file, compressed, ReadyToRun | 82.3 MB |

Beside the exe the publish folder holds `WebView2Loader.dll` (195 KB, native, needed), the pdb (593 KB) and the
WebView2 packages' XML docs (657 KB, useless at run time).

### What the exe holds (IL sizes, Debug build)

| Assembly | Size | Share | Why it is there |
|---|---|---|---|
| `Microsoft.Windows.SDK.NET.dll` | **24.9 MB** | ~70 % | The WinRT projection of the **whole** Windows SDK, brought by the `windows10.0.19041.0` target |
| `ImageGridFusion.dll` | 2.7 MB | ~8 % | The app (~69 000 lines) |
| `Microsoft.Web.WebView2.Core.dll` + WinForms | 0.7 MB | | X sign-in window |
| `WinRT.Runtime.dll` | 0.6 MB | | CsWinRT's runtime |
| `SkiaSharp.dll` | 0.56 MB | | RapidOCR |
| `Google.Protobuf.dll` | 0.49 MB | | Tokenizers (SentencePiece) |
| `System.Numerics.Tensors.dll` | 0.41 MB | | ONNX Runtime |
| `Microsoft.ML.Tokenizers.dll` | 0.33 MB | | SigLIP 2's tokenizer |
| `Microsoft.ML.OnnxRuntime.dll` (managed) | 0.24 MB | | The engines |
| `Clipper2Lib.dll`, `RapidOcrNet.dll` | 0.18 MB | | RapidOCR |

The app uses **eight** WinRT namespaces of the thousands the projection holds: `Windows.Data.Pdf`
(`Imaging/PdfPages`), `Windows.Media.Editing` (`Imaging/VideoFrames`), `Windows.Media.Audio` and
`Windows.Media.Render` (`UI/PreviewSound`), `Windows.Media.Ocr`, `Windows.Graphics.Imaging` and
`Windows.Globalization` (`Explorer/ContentExtractor`), `Windows.Storage` / `Windows.Storage.Streams`.

ReadyToRun adds 8.3 MB (precompiled native code beside the IL) and buys the start-up time it was chosen for.

### Memory at rest

Read in the code (`FileExplorerPanel.LoadAndScanAsync`): at start-up the explorer loads, besides the file index,

| Index | Loaded | Weight |
|---|---|---|
| `files.content` (OCR texts, tags, captions) | Always | Up to 32 KB of text a file; the word boxes decoded only when the arrow needs them (RULES.md § Content OCR Passes) |
| `files.faces` (`FaceIndex`) | Always | 128 `float` per face (SFace) — 512 bytes —, then `Regroup()` computes the groups at once |
| `files.vision` (`VisionIndex`) | Always | 768 `float` per image — ~3 KB, ~30 MB for 10 000 images — one `float[]` object per file, per root, each secondary source's too |

Already bounded, nothing to do: the thumbnail cache (LRU, 200 items / 64 MB), the online thumbnails (200), the
enlargements (`SourceImage.KeptUpscales`, 2), the ONNX sessions (released after 5 minutes or at the end of their pass,
RULES.md § Engine Memory). The GC runs on its defaults (workstation, concurrent): no runtimeconfig setting.

---

## Project Split, Rejected

Splitting the app into projects, each a DLL loaded when its feature is first used, gains **nothing** here:

- **Memory**: .NET already loads an assembly at its first use, and a single-file bundle maps the exe — the pages of
  a code never run are never read into memory. A rare effect's code costs no RAM until it runs, split or not.
- **Size**: with every feature shipped (scoping answer), the DLLs sum to the same bytes as the bundle. The size would
  only drop by moving a DLL out of the distribution — a downloadable component, refused.
- **Cost**: a plugin boundary — interfaces, loading by reflection, the internal types the effects share
  (`ImageLook`, `Compositor`, `GridPreview`) made public — across a codebase whose rules lean on one definition per
  thing.

What does weigh, and what this workfile acts on: the WinRT projection (size), the embeddings' width (memory at
rest), what is kept while the window is hidden (memory at rest).

---

## Distribution Comparison

| Option | Exe | Needs on the machine | Start-up | Verdict |
|---|---|---|---|---|
| **A** — Current: framework-dependent, ReadyToRun | 39.7 MB | .NET 10 Desktop Runtime | Fast | Reference |
| **B** — Framework-dependent, IL only | 31.4 MB | Same | Slower: everything JIT-compiled at first use (to measure) | −8 MB for a slower start |
| **C** — Self-contained, compressed | 82.3 MB | Nothing | Slower: the bundle decompressed into memory at each start | Twice the size; the only one without the runtime |
| **D** — A + a WinRT projection of the namespaces used, kept out of ReadyToRun | **29.1 MB** (measured) | Same as A | Same as A; the projection compiled at its first WinRT call | **Implemented**: −10.6 MB |

**D is implemented**: the 24.9 MB projection replaced by one generated for the namespaces the app uses and every
namespace their types reach — 105 of the SDK's 339 —, in an assembly of its own kept out of ReadyToRun (§ WinRT
Projection). Compiled into the app's assembly and precompiled with it, as first designed, the exe grew to 47.5 MB.

---

## WinRT Projection

**What a projection is.** Windows offers some of its features — reading a PDF, taking a frame out of a video, the
OCR, the AudioGraph — through its WinRT API, described in metadata files (`.winmd`), not in .NET. For C# to call
them, a **projection** assembly declares each Windows type as a C# class that forwards its calls to Windows. Microsoft
ships one projection covering **all of Windows** — Bluetooth, maps, sensors, Xbox, payments… —, the 24.9 MB
`Microsoft.Windows.SDK.NET.dll`, brought in as soon as the target names a Windows version. Its classes are
descriptions only: the features themselves live in Windows. A projection restricted to the eight namespaces the app
calls does the same work for those, in a fraction of the bytes; the app's code calling them is unchanged.

- The target keeps **`net10.0-windows10.0.19041.0`** — the output folder, where the Debug build's data lives, does
  not move — and **`IncludeWindowsSDKRefFrameworkReferences` false** drops `Microsoft.Windows.SDK.NET.dll`, in the
  app and the tests.
- **`src/ImageGridFusion.WinRT`**, a library of generated code only: **`Microsoft.Windows.CsWinRT`** generates the
  projection at build time from the Windows SDK's metadata — `Microsoft.Windows.SDK.Contracts` 10.0.19041.1, its winmd
  files read, nothing referenced. The app references it and keeps it out of ReadyToRun (`PublishReadyToRunExclude`):
  IL in the exe, compiled at its first call — a PDF, a video, the OCR, a sound —, never on the start-up's path. No pdb.
- **`WinRTSeedNamespaces`**, in its csproj, lists the namespaces the code calls, each with the files needing it.
  **`tools/winrt-closure.py`** generates a full projection into a temp folder, follows every `global::Windows.…` type
  each namespace reaches, and writes between the `winrt-closure` markers: the namespaces included (105), the types an
  exclude's prefix would shadow (CsWinRT compares plain strings: excluding `Windows.System.Power` excludes the type
  `Windows.System.PowerState`), and the namespaces below an included one left out (163).
- A new WinRT type of a namespace not projected fails the build: its namespace joins the seeds, the script runs again.
- **Spike passed**: −10.6 MB, over the 10 MB floor. Checked at run time by tests: a PDF opened and rendered, an image
  read by Windows OCR — and, once, by a throwaway test: a video's frame rendered and its sound found, an AudioGraph and
  its device output created.

---

## Embeddings in Memory

Every index stays loaded at start-up, as today: with every option on, each is needed.

- **The vision embeddings are kept as `Half`** in memory (`VisionIndex`): half the weight, the file unchanged on
  disk — read as `float`, converted at load, converted back at write. The dot products convert on the fly; a
  similarity differing by ~1e-3 keeps the same ranking in practice (pinned by a test).
- **In blocks of 48 embeddings** shared by the images of a root rather than one `float[]` per file (`ImageEmbedding`:
  a block, an offset): a block never moves, so an embedding handed out keeps reading it, and stays under the large
  object heap's threshold; a slot given back — a file dropped or analysed again — is reused. Its spread over the
  concepts is kept with it (`ImageEmbedding.SpreadOver`), replacing the weak table keyed by the `float[]`.
- **The face embeddings stay `float`**: 512 bytes a face, and the grouping compares them to thresholds a rounding
  could tip.
- `files.content` stays as it is: its word boxes are already decoded on demand.

---

## Memory While Hidden

When the window is **hidden in the tray** (closed to the tray) or **minimised**, the app gives back what it can
rebuild (`MainForm.ReleaseWhileHidden`, from `OnVisibleChanged` and `OnResize`):

- the file explorer's thumbnail caches — the tiles' and the Details view's strips — and the GIPHY thumbnails
  (`FileExplorerPanel.ReleaseThumbnails`);
- the preview's composed canvas (`GridPreview._cache`) and the reduced copies of the cells', the layers', the
  background's and the edit view's contents (`GridPreview.ReleaseDrawn`, `SourceImage.ReleaseShown`);
- then one compacting GC (`GCSettings.LargeObjectHeapCompactionMode` once), as *Unload engines* does.

Shown again, they are rebuilt as they are drawn. The grid's images, their enlargements and cut-outs are kept: they
cost a computation to rebuild.

---

## GC Settings

- **`GCConserveMemory`** (runtimeconfig, 0–9) compacts the large object heap when it fragments — where the bitmaps'
  buffers live. Tried at 5 and measured: 93.4 MB at rest against 76.9 MB without, no gain — **not kept**.
- **Concurrent GC** stays on: turning it off saves a background thread's memory but pauses the UI on every full
  collection.

---

## Publish Folder

- The WebView2 XML docs are left out of the publish (`PublishReferencesDocumentationFiles` false).
- The pdb stays: `errors.log`'s stack traces read it for line numbers.

---

## Measurement Protocol

Before the first change and after each part, the same three numbers, kept in `## Implementation Log`:

| Number | How |
|---|---|
| Exe size | `dotnet publish -c Release`, the exe's bytes |
| Start-up | Time from the process start to the window shown (`MainForm.OnShown`), median of 5 launches |
| Memory at rest | The process's private bytes 30 s after start-up, **every analysis on**, the explorer on its favorites, the grid empty — the Debug build's exe, with the index and settings next to it in the repository |
| Memory under load | The peak private bytes of an MP4 export of a grid of videos (`GridExport.Result.PeakPrivateBytes`), every analysis on |

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| An embedding stored as `Half` gives a dot product within 1e-3 of the `float` one, and the same ranking over a set of embeddings | `tests/ImageGridFusion.Tests/Explorer/VisionIndexHalfTests.cs` | Create |
| `files.vision` written then read keeps its embeddings (format unchanged on disk), each file's found in its block | `tests/ImageGridFusion.Tests/Explorer/VisionIndexHalfTests.cs` | Create |
| A file analysed again keeps its new embedding only; a slot given back is reused | `tests/ImageGridFusion.Tests/Explorer/VisionIndexHalfTests.cs` | Create |
| The projection reaches Windows at run time: a PDF opened and rendered, an image read by Windows OCR | `tests/ImageGridFusion.Tests/Imaging/WinRtProjectionTests.cs` | Create |

The release while hidden and the GC setting are checked by measurement and by hand, not by unit tests.

---

## Open Questions

- [x] ~~Option D (the trimmed WinRT projection, ≈ −20 MB, same start-up) — go, with the spike's 10 MB floor?~~ →
      Yes, spike first: built and measured before anything else, dropped under a 10 MB gain
- [x] ~~Option B too (IL only, −8 MB more, a slower start-up) — or keep ReadyToRun?~~ → ReadyToRun kept
- [x] ~~Release the caches while the window is hidden in the tray?~~ → Yes
- [x] ~~Which index measures the memory at rest — the Debug build's in the repository, or the exe the user runs daily
      (its path)?~~ → The Debug build's, next to its exe in the repository

---

## Design Iterations

### Iteration 1 — 2026-11-20

Initial design from the scoping answers (every axis, every feature shipped, distribution compared) and the
measurements: the project split rejected; the exe's weight traced to the WinRT projection (24.9 MB of 39.7 MB), a
projection of the eight namespaces used proposed; the faces and vision indexes loaded only while their analysis is on,
the embeddings as `Half` in memory; caches released while hidden; `GCConserveMemory` tried; the WebView2 docs left out
of the publish.

### Iteration 2 — 2026-11-20

The user: optimise as if **every option were on** — turning an option off does not justify an optimisation. The
faces and vision indexes loaded only while their analysis is on are dropped: every index stays loaded at start-up.
The embeddings part becomes the vision embeddings as `Half` in **one flat array per root**, the face embeddings kept
as `float`. The measurements run with every analysis on, and add the memory under load. The user did not follow the
projection part: § WinRT Projection opens with what a projection is.

### Iteration 3 — 2026-11-20 — ✅ Implemented

Every Open Question answered: the trimmed projection agreed, spike first; ReadyToRun kept; the display caches
released while the window is hidden; the memory measured on the Debug build's index. Go given for code, unit tests
and documentation, in the worktree `.claude/worktrees/exe-size-and-memory`, branch `feature/exe-size-and-memory`.

### Iteration 4 — 2026-11-20 — 🧭 Implementation choices

- **The projection is an assembly of its own, kept out of ReadyToRun** — divergent. Compiled into the app's assembly
  as designed, the closure (105 namespaces) made 14 MB of IL that ReadyToRun precompiled: the exe grew to 47.5 MB. In
  `src/ImageGridFusion.WinRT`, excluded from ReadyToRun, it stays IL: 29.1 MB. Its code is compiled at its first WinRT
  call — a PDF, a video, the OCR, a sound —, the user's first idea, applied where it pays.
- **The target framework is kept** (`net10.0-windows10.0.19041.0`) — divergent: `IncludeWindowsSDKRefFrameworkReferences`
  false drops the SDK projection without moving the output folder, where the Debug build's data lives.
- **`tools/winrt-closure.py`** — not designed: CsWinRT's filters are string prefixes, so including `Windows.UI` brought
  all of XAML and the hand-made list exploded. The script computes the exact closure and writes it into the csproj; it
  also re-includes the types an exclude would shadow (`Windows.System.PowerState`).
- **Blocks of 48 embeddings** instead of one flat array per root — closest variant: a growing flat array would move
  under a search reading it, and land on the large object heap. Slots given back are reused.
- **The spread cache moved onto the embedding** (`ImageEmbedding.SpreadOver`): the weak table was keyed by the
  `float[]` that no longer exists.
- **`WinRtProjectionTests`** added beyond the Test Impact table: the projection's run-time check, kept as tests.
- **`GCConserveMemory` not kept**, as the design allowed: no gain measured.
- **The memory under load is not measured**: it needs an export driven from the window.
- No project rule broken.

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 3 | 2026-11-20 | The WinRT projection, the `Half` embeddings, the release while hidden, the publish folder; `GCConserveMemory` tried, not kept |
| Unit tests | 3 | 2026-11-20 | `VisionIndexHalfTests` (5), `WinRtProjectionTests` (2); the whole suite run once after the projection — structural |
| README | 3 | 2026-11-20 | Nothing user-visible changes: no README change. `RULES.md` § WinRT Projection, § Memory While Hidden and the Vision pass's `Half`; `CONTRIBUTING.md` / `.fr.md` § WinRT Projection |

### Measurements

| Number | Before | After | How |
|---|---|---|---|
| Exe (Release publish) | 39.7 MB | **29.1 MB** | The exe's bytes |
| Publish folder beside the exe | pdb, `WebView2Loader.dll`, 2 XML docs (657 KB) | pdb, `WebView2Loader.dll` | |
| Memory at rest (Debug, every analysis on) | 94.6 MB private, 179 MB working set | **76.9 MB** private, 156 MB working set | Median of 5, 30 s after the window shows |
| Start-up (Release, no data) | 887 ms | 935 ms | Median of 7; ranges 855–1274 and 788–1351 overlap: no measurable change |
| Start-up (Debug, every analysis on) | 1261 ms | 1373 ms | Median of 5; range 1159–2083: noise |
| Memory under load | — | — | Not measured: an MP4 export is driven from the window |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | What matters most? | The exe's size, the memory at rest, the memory under heavy use, the start-up time — all four | 2026-11-20 |
| 2 | Which distribution form is acceptable? | Compare the options before deciding | 2026-11-20 |
| 3 | Could rare features become downloadable components? | No — everything shipped | 2026-11-20 |
| 4 | Simple or tricky subject? | Simple — one scout pass | 2026-11-20 |
| 5 | Is .NET included in the exe or required on the machine? | Required: the exe is framework-dependent (answered by the agent) | 2026-11-20 |
| 6 | Option D, the trimmed WinRT projection, with the spike's 10 MB floor? | Not answered — the user asked what a projection is (Iteration 2) | 2026-11-20 |
| 7 | Option B too (IL only), or keep ReadyToRun? | Not answered (Iteration 2) | 2026-11-20 |
| 8 | Release the caches while the window is hidden in the tray? | Not answered (Iteration 2) | 2026-11-20 |
| 9 | Which index measures the memory at rest? | Not answered (Iteration 2) | 2026-11-20 |
| 10 | — (user's message) | Optimise with every option on; an option off justifies no optimisation; the projections not understood | 2026-11-20 |
| 11 | Option D again, after the projection explained as a dictionary (asked by the next-step box) | Yes, spike first | 2026-11-20 |
| 12 | Option B too (IL only), or keep ReadyToRun? | Keep ReadyToRun | 2026-11-20 |
| 13 | Release the caches while the window is hidden in the tray? | Yes | 2026-11-20 |
| 14 | Which index measures the memory? | The Debug build's in the repository | 2026-11-20 |

---

*Last updated: 2026-11-20*
