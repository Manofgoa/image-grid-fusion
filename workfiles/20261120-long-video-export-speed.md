# Long Video Export Speed

> Working document — make the MP4 export of a long, edited video much faster, and let the user trade
> quality for speed with an estimate of what each choice costs.
> This file is the source of truth for the planned work until implemented,
> then the log of every adjustment made to it afterwards.

---

## Overview

Exporting a long video (several minutes) as an MP4 — Copy or Save — takes far longer than the video
lasts, even when the only changes are cheap ones: a Background and the Borders. The typical case is
**one video alone in the grid** (user, 2026-11-20).

Goals:

1. **Faster with the same file** — every gain that leaves the output unchanged is taken, always.
2. **Choices that trade quality for speed** — each one the user's to pick: the GPU encoder, a speed /
   quality setting.
3. **An estimate** of the duration and the size the export will take with the choices made.

Out of scope: the GIF export, the still exports (PNG, JPEG).

---

## Where the Time Goes Today (scout pass, 2026-11-20)

`GridExport.RenderAnimation` runs **one thread, one frame after the other**, at a fixed 30 fps:

| Stage | What it does per frame | Cost |
|---|---|---|
| **Decode** | `VideoReader.Read`: Media Foundation's source reader, **software** decode, converted to RGB32 by `MF_SOURCE_READER_ENABLE_VIDEO_PROCESSING` (software), then copied into a **new `Bitmap`** each frame (`ToBitmap`) | Software H.264 decode + colour conversion + an allocation and a copy per frame |
| **Compose** | `Compositor.Draw` → `DrawCell` in GDI+, `HighQualityBicubic` + `CompositingQuality.HighQuality`, single-threaded. With a Background in an **extending fill** (Corner pixel, Miter, Background corners), `DrawBackground` first renders the image **alone into a cell-sized intermediate bitmap**, extends its edges over the bands (`EdgeExtension.Draw`), then the image is drawn **again** over it | The image scaled twice in high-quality bicubic, plus the edge extension — probably the largest share at 1920 px |
| **Hand over** | `VideoEncoder.WriteFrame`: a new MF memory buffer, the canvas copied **row by row through a managed array** (two copies per row) | Two full-frame copies |
| **Encode** | `IMFSinkWriter` created with **no attributes**: Microsoft's **software** H.264 encoder (High profile, bitrate from `OutputEstimate.VideoBitrate`), the writer's own RGB32 → NV12 conversion in software | Software encode, the conversion included |
| **Wait** | `WaitForEncoder` sleeps 1 ms at a time while more than three frames are queued (§ Export Memory) | Composing and encoding do not overlap much |

- The decode, the compose and the encode never run at once: a multi-core machine does one stage at a
  time.
- The `fast` path of `Compositor` (bilinear, `HighSpeed`) exists — the preview's — but the export never
  uses it.
- 30 fps whatever the source: a 25 fps video gets 20 % more frames to compose and encode than it holds.
- **Nothing measures the stages**: the memory probe (`GridExport.MemoryProbe`) logs memory, not time.
  The first step of the work measures them, so the gains below are ranked on numbers, not guesses.

---

## Planned Work

### 1. Measure (Debug log, then the summary)

The memory probe also times each stage — decode, compose, hand over to the encoder (its wait included) —
summed over the export, written to the Debug log `fusion-<stamp>.log` (a `stages` line) and to
`GridExport.Result.Times`. The reference export — a 1080p video of 20 s at 25 fps, Background (Corner pixel)
and Borders, the Twitter format, Video size 1920 → 600 frames of 1920 × 1004 — measured on this machine:

| Code | Choice | Time | Frames / s | Decode / compose / encode (busy) | File |
|---|---|---|---|---|---|
| Before (`main`) | — | 29.8 s | 20.1 | — | 5.4 MB |
| After | CPU, Quality | 16.2 s | 37.1 | 8.7 / 15.2 / 2.0 s | 5.4 MB |
| After | CPU, Balanced (25 fps) | 12.2 s | 40.9 | 7.6 / 11.4 / 1.8 s | 4.7 MB |
| After | CPU, Fast (25 fps) | 12.0 s | 41.6 | 7.3 / 11.1 / 1.8 s | 4.7 MB |
| After | GPU, Quality | 12.8 s | 46.9 | 6.8 / 12.2 / 1.1 s | 2.5 MB |
| After | GPU, Fast (25 fps) | 10.8 s | 46.4 | 6.7 / 10.3 / 0.9 s | 2.5 MB |

The composition is now the stage the export waits for (one thread, ~20 ms a frame at 1920 px); a real
video — richer than the synthetic one — makes the CPU encoder's share larger, the GPU's choice worth more.

### 2. Gains That Keep the Same File (always on)

| # | Gain | Output |
|---|---|---|
| A | **A pipeline of three threads** — decode ahead, compose, encode — joined by bounded queues (`Imaging/FramePipeline`: 2 decoded frames ahead, 1 composed canvas ahead, § Export Memory's budget kept), so the stages run at once | Identical |
| B | **Decode into reused bitmaps**: the frames a source replaced given back to its reader (`AnimationReader.Recycle`), a video's reader drawing into them again (4 kept at most) | Identical |
| C | **One copy into the MF buffer**, and one out of it: `MFCopyImage` (`MediaFoundation.CopyImage`), no managed array | Identical |
| D | **The Background's intermediate image reused**: an opaque, unturned image drawn alone at the cell's size for the extended edges is copied over them (`Compositor.DrawCopied`) instead of scaled a second time | Identical — verified pixel for pixel by `CompositorBackgroundTests` |
| E | **Hardware-assisted decode** | Not implemented: kept out (see Iteration 5) |
| F | **The writer's queue given room after 250 ms**, not 2 s, when it does not drain (`VideoEncoder.EncoderStall`) — added by the run, see Iteration 5 | Identical |

### 3. Choices That Trade Quality for Speed (the user's)

| Choice | Effect |
|---|---|
| **Encoder** — **Auto** (the default), CPU or GPU | GPU: the hardware H.264 encoder (`MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS`, a Direct3D 11 device handed to the writer by `MF_SINK_WRITER_D3D_MANAGER`, the RGB32 input converted by the writer) — much faster, quality at equal bitrate a little different; whether the writer took it read back from its transforms (`VideoEncoder.UsesGpu`). CPU: today's software encoder. **Auto**: the GPU when Windows lists a hardware H.264 encoder (`HardwareEncoding.Available`), the CPU otherwise. A GPU export that fails is written again whole by the CPU (`Result.GpuFailed`), the summary saying so |
| **Speed / quality** — **Quality** (the default), **Balanced**, **Fast** | **Quality**: today's file. **Balanced**: the encoder's quality-vs-speed at 33 (`CODECAPI_AVEncCommonQualityVsSpeed`). **Fast**: at 0. The composition's `fast` path (bilinear) is **no part of Fast**: measured slower than the high-quality one with the image's mirrored edges (see Iteration 5). **Frame rate**: Quality keeps 30 fps; Balanced and Fast follow the fastest playing video's rate at its speed, 30 fps at most, 30 fps when a playing content has no rate of its own (GIF, PDF, text) or an Animations motion moves one, and for a grid without a video (`ExportChoice.FrameRateFor`); the bitrate follows the frame rate |

**Where**: in the **Copy ▾ and Save ▾ menus** (user, 2026-11-20), as **checked settings** — an *Encoder*
group (Auto, CPU, GPU) and a *Speed / quality* group (Quality, Balanced, Fast) — applied by the main Copy
and Save buttons and the animated entries alike, **shared** by both menus (the same setting shown in
each) and **remembered** between sessions in `settings.json` (§ App Settings). Out of the undo history;
no Reset touches them.

### 4. The Estimate

The duration and the size the export will take with the choices made (Q4):

- **Size**: `OutputEstimate` already gives the worst case for the MP4 (§ Output Readout); a choice
  changing the bitrate changes it there.
- **Duration**: none today. Measured, not guessed, **both ways** (user, 2026-11-20): the throughput
  measured on the previous exports — frames per second per encoder and level, scaled by the canvas's
  pixels, kept in the settings —, and, while there is no measure yet for a choice, a **trial render** of
  a few frames of the grid as it stands.
- **The throughput**: canvas pixels × frames ÷ seconds of the frames (the encoder's opening left out),
  kept per encoder asked and level (`cpu.quality`, `gpu.fast`…) in `settings.json`
  (`AppSettings.ExportThroughputs`), the latest measure winning — every MP4 export and every trial render
  writes it (`Composition/ExportDuration`).
- **The trial render** (`GridExport.TrialRender`): 20 frames, silent, into `%TEMP%\ImageGridFusion\export-trial\`,
  the file deleted; run when a Copy ▾ or Save ▾ menu opens, one after the other, for each choice the
  menus show without a measure — the three levels with the encoder in force, the three encoders with the
  level in force —, the entry reading *estimating…* meanwhile, the preview's readers closed as during an
  export; the menu closed, the trial stops after its frame, and an export waits for it to end. A choice
  whose trial fails shows its size alone for the session.
- **Shown** (user, 2026-11-20): on **each choice of the ▾ menus** — `Balanced — ≈ 2 min 05 s · ≈ 380 MB` —,
  in the **output readout** — `MP4 · ≈ 412 MB · export 2 min 10 s · 1920 × 1004`, the duration once measured
  with the choice in force — and in its **tooltip**: the encoder the choice resolves to, the level, and that
  the duration was measured — or that it is not yet, and how to get it.
- **During the export**: `Exporting the video… 42 % · 1 min 05 s elapsed · 1 min 30 s left` — the time
  left once 2 % and 2 s are done (`ExportDuration.Left`). The summary after it names the encoder that wrote
  the video, and its frame rate when not 30 fps.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| The pipeline's stages: every frame in order, the first failure thrown as raised, a cancellation stopping them, the frames left dropped | `tests/ImageGridFusion.Tests/Imaging/FramePipelineTests.cs` | Create |
| An MP4 export of a video with Background + Borders: 30 fps at Quality, the source's 25 fps at Balanced and Fast, the GPU encoder writing a playable video (or the CPU taking over), the trial render deleting its file, a cancelled export deleting its file | `tests/ImageGridFusion.Tests/Imaging/GridExportTests.cs` | Create |
| The Background drawn from the reused intermediate image is pixel-identical to the scaled path (each extending fill, high-quality and fast) | `tests/ImageGridFusion.Tests/Composition/CompositorBackgroundTests.cs` | Create |
| The frame rate per level, the encoder Auto resolves to, each level's quality-vs-speed, the frame rate's arithmetic | `tests/ImageGridFusion.Tests/Composition/ExportChoiceTests.cs` | Create |
| The duration estimate: the throughput scaled by the canvas and the frames, the time left, the throughputs as kept; the MP4 size per frame rate | `tests/ImageGridFusion.Tests/Composition/ExportDurationEstimateTests.cs` | Create |
| Two transformers hand the frames back in order (Iteration 7) | `tests/ImageGridFusion.Tests/Imaging/FramePipelineTests.cs` | Update |
| A video decoded smaller keeps its picture to the bottom row; a reduced export writes every frame (Iteration 7) | `tests/ImageGridFusion.Tests/Imaging/GridExportTests.cs` | Update |

---

## Open Questions

- [x] ~~Q1 — Where are the encoder and the speed / quality chosen: app settings of the ⚙ menu (like the
  Video size), entries of the Copy ▾ / Save ▾ menus, or a small window opened before a long export?~~ →
  The Copy ▾ / Save ▾ menus (how: Q8)
- [x] ~~Q2 — Which speed / quality levels, and what does each give up (composition bilinear, encoder
  preset, frame rate)? Which is the default — today's quality?~~ → Three levels, Quality (today's file)
  the default, then Balanced and Fast
- [x] ~~Q3 — The encoder's default: CPU (today's file), GPU, or Auto (GPU when there is one)?~~ → Auto
- [x] ~~Q4 — How is the duration estimated: from the throughput measured on the previous exports (kept per
  choice in the settings, nothing before the first), from a short trial render of a few frames when
  asked, or both?~~ → Both: the kept throughput, the trial render while there is none
- [x] ~~Q5 — Frame rate: keep a fixed 30 fps, or follow the source video's rate (a 25 fps source → 25 fps
  file, fewer frames)? Always, or as part of a faster level?~~ → By level: Quality keeps 30 fps, Balanced
  and Fast follow the source
- [x] ~~Q6 — During the export, show the time left (and the elapsed time) next to the progress?~~ → Yes,
  elapsed and left
- [x] ~~Q7 — Where is the estimate shown: the output readout (`PNG · ≈ 24.7 MB · …`) with a duration
  added, its tooltip, the place of Q1, or several?~~ → All three: each ▾ choice, the output readout, its
  tooltip
- [x] ~~Q8 — How do the Copy ▾ / Save ▾ menus hold the choices: checked settings (encoder, level) applied by
  the main button, remembered and shared by both menus; or entries exporting at once with that choice,
  as the PNG max size entries do?~~ → Checked settings, remembered, shared by both menus
- [x] ~~Q9 — The composition is now the stage the export waits for (one thread, ~20 ms a frame at 1920 px):
  compose two frames at once on two threads? Found by the run, out of the frozen scope.~~ → Yes (Iteration 7)
- [ ] Q10 — The preview's own `fast` path (bilinear with the mirrored edges) is slower than its high-quality
  one, as measured for the export: look at it? Found by the run, out of the frozen scope.
- [x] ~~Q11 — A reduced export still decodes and scales full 1080p frames: have Media Foundation decode them
  straight at about the size they are drawn at (pixels a little different from today's bicubic), and/or
  compose two frames at once (Q9)?~~ → Both (Iteration 7)
- [ ] Q12 — The Background's extending fills cost ~18 ms a frame whatever the canvas: make them cheaper (the
  extension computed once while the image does not move, only its edges' pixels read again)? Found by the run.
- [ ] Q13 — The surface cascade's export on the pipeline too — the levels' frame rate, decoding at the drawn size, two
  composers? Found at the merge (Iteration 9).

---

## Design Iterations

Chronological log of design refinements, of the choices the implementation run
took on its own — flagged `🧭 Implementation choices` — and of every adjustment
requested afterwards — flagged `⚙️ Post-implementation`. One entry per request,
in the order the requests were made.

### Iteration 1 — 2026-11-20

Initial design from the scoping answers (one video alone, MP4, every trade-off offered as a choice with
an estimate, a straightforward subject) and a scout pass over `GridExport`, `VideoReader`,
`VideoEncoder` and `Compositor`: the export is single-threaded and entirely in software — decode,
high-quality GDI+ composition (the image scaled twice with an extending Background), two copies per
frame, software H.264. Planned: measure first, then the gains keeping the same file (pipeline, reused
bitmaps, one copy, the Background's intermediate image reused, hardware decode if identical), then the
GPU encoder and a speed / quality setting as the user's choices, with a duration and size estimate.

### Iteration 2 — 2026-11-20

Q1–Q4 answered: the choices live in the Copy ▾ / Save ▾ menus; three levels, Quality (today's file) the
default; the encoder Auto by default; the duration estimated from the previous exports' throughput, a
trial render standing in while there is none. Q8 added: how the ▾ menus hold the choices.

### Iteration 3 — 2026-11-20

Q5–Q8 answered, every question settled: Quality keeps 30 fps, Balanced and Fast follow the source's rate;
the elapsed time and the time left shown during the export; the estimate on each ▾ choice, in the output
readout and its tooltip; the choices are checked settings of the ▾ menus, remembered and shared by Copy and
Save. Delivery steps added for the docs these touch: SHORTCUTS untouched (no key), GLOSSARY, RULES
(§ Output Readout, § Export Memory), the UI texts in both resource files.

### Iteration 4 — 2026-11-20 — ✅ Implemented

Go given: code, unit tests and documentation, in a worktree (`.claude/worktrees/long-video-export-speed`,
branch `feature/long-video-export-speed`). The scope is the design sections as they stand at Iteration 3.

### Iteration 5 — 2026-11-20 — 🧭 Implementation choices

- ⚠️ **Rule broken — § Export Memory's two seconds** (RULES.md): the writer's queue now gets more room after
  250 ms without draining, not 2 s. Measured: the software encoder takes its first ~17 frames before it turns
  any out, so every CPU export waited three times 2 s at its start — 6 s of a 60-frame export's 6.6 s; a
  trial render of 20 frames would have measured that wait, not the export's pace, and the estimates would
  have been several times too long. The limit reached is the same, sooner. RULES.md updated (§ Export Memory,
  § Export Speed). Not in the frozen design (gain F): taken as the closest workable variant of the trial
  render the design describes.
- **The composition's fast path is no part of Fast**: measured on a 1920 × 1080 frame drawn into a 1866 ×
  1004 box, GDI+'s bilinear with the image's mirrored edges (`TileFlipXY`) takes 24 ms, the high-quality
  bicubic 19 ms; bilinear is faster only without the mirrored edges, which leaves a half-transparent rim
  around the image, read by the Background's extended edges. Fast is the source's frame rate and the
  encoder's quality-vs-speed at 0; Balanced at 33.
- **Hardware decode (gain E) kept out**, not tried: a GPU's YUV → RGB conversion is not the software
  converter's, so its frames would not be identical, the design's condition; the decode stage is not the
  one the export waits for (6.7–8.7 s of busy time against the composition's 10–15 s).
- **The pipeline's depths**: 2 decoded frames ahead, 1 composed canvas ahead — 3 canvases at most, the
  decoded frames given back to the video's reader (4 kept).
- **Rates as fractions** (`FrameRate`): 29.97 fps is written as 29970 / 1000; `Animation.FrameCount` /
  `FrameTime` are its 30 fps, unchanged.
- **The duration's key is the encoder asked**, not the one used: a GPU asked and fallen back measures what
  choosing the GPU gives.
- **The trial render**: 20 frames, silent (the mix of a whole long soundtrack would cost more than the
  frames), the frames' time only (the encoder's opening left out); run for the choices the menus show
  without a measure, one after the other; the preview's readers closed meanwhile (`SuspendPlayback`), as an
  export does — two readers of one GIF at once is not something the app does elsewhere. Exports and still
  renders wait for it (`StopTrialsAsync`). A trial that fails leaves its choice with its size alone for the
  session.
- **The menus**: two submenus, *Video encoder* and *Speed / quality*, after the PNG max size entries — the
  values have no icon (RULES § Icons: the values of a submenu), the submenus 🎛️ and ⚡. GPU is disabled, its
  tooltip saying why, when Windows lists no hardware H.264 encoder. Auto reads `Auto (GPU)` or `Auto (CPU)`.
- **The summary after an MP4 export** names its encoder (`GPU encoder`, `CPU encoder — the GPU's failed`) and
  its frame rate when not 30 fps — not in the design, the readout's tooltip being the place it named.
- **The output readout's width** is measured on the widest text with a duration, so the buttons stay put when
  the duration appears.
- **Tests**: the pipelined export's frames are not compared with the sequential export's — that code is gone;
  the pipeline is tested on its own (`FramePipelineTests`) and the export end to end on a video the test writes
  (`GridExportTests`). The GPU encoder's choice is tested there rather than in a `VideoEncoderTests` of its own.
  The settings round-trip is not tested: `AppSettings` writes the real `settings.json` next to the exe; the
  throughputs' format is tested in `ExportDurationEstimateTests` instead.
- **Not verified in the app's UI** by the run — no UI automation: the menus, the trials, the readout and the
  time left are left to the hand test.

### Iteration 6 — 2026-11-20 — ⚙️ Post-implementation — A long video's preview and export

User, on a 7-minute video downloaded from X (1920 × 1080, 30 fps, 7 min 24 s, 316 MB): the preview does not
show — it should, even degraded —, and 20 minutes to export is too long.

Measured on that file, with the run's code:

- **The preview's first frame takes 20 s**: the video starts at 10 % of its length (`VideoFrames.InitialPage`,
  44 s), and a reader that has shown nothing yet decodes from the start instead of seeking
  (`VideoReader.Read` seeks only from a frame already shown). The longer the video, the longer the preview
  stays blank; the export's first frame pays it too. Fix: a reader seeks whenever the time asked lies more
  than `SeekAhead` past where its decoder stands, a frame shown or not.
- **The export** with the run's code: 600 frames at 33.6 fps on the CPU, 37.7 on the GPU — the whole video
  in about 6.6 and 5.9 minutes; the composition is the stage the export waits for (29 ms a frame), then the
  decoding (19 ms). The 20 minutes were likely measured on the former code. Going further is Q9 (the
  composition on two threads) and hardware decoding (kept out: frames not identical): asked.
- User, same video: a reduced export (664 × 445, exact pixels), its trim from 1:43 to 4:08, Background and green
  borders, stays at 0 % for ages — the same cause: its first frame 1:43 in. After the fix, the first frame at
  1:43 takes 0.5 s (20 s before). At 664 × 445 the composition still takes ~30 ms a frame: scaling a 1080p frame
  down in high-quality bicubic costs by the source's size, not the canvas's. Q11 asked.

### Iteration 7 — 2026-11-20 — ⚙️ Post-implementation — Decoding at the drawn size, composing on two threads

User: both (Q9, Q11).

- **Decoding at the drawn size** (gain G): a video playing in a cell drawn smaller than its frames — the export's
  canvas reduced, a small cell — is decoded by Media Foundation straight at about the size it is drawn at
  (`MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING`, the frame size asked for), never larger than its frames:
  its scale is the one the canvas sizing reads (`CanvasSizer.DrawnScale`), a little more with an Animations
  motion zooming in. The composition then scales small frames. The pixels differ a little from today's
  bicubic from the full frame; the layers and the Grid background's image keep their full frames.
- **Composing two frames at once** (gain H): the composition stage on two threads, the frames handed to the
  encoder in order; a decoded frame shared by several frames given back once the last of them is composed.
  The file is unchanged.

### Iteration 8 — 2026-11-20 — 🧭 Implementation choices (Iterations 6–7)

- **The seek**: a reader seeks whenever the time asked lies more than 2 s from where its decoder stands — the file's
  start when opened, the last seek's time —, a frame shown or not; a seek past the file's end ends the reading
  rather than failing (`SetCurrentPosition` refuses it). The 7-minute video's frame at 1:43: 20 s → 0.5 s.
- **Decoding at the drawn size**: with `MF_SOURCE_READER_ENABLE_ADVANCED_VIDEO_PROCESSING`, the output size asked
  for, even, from the aperture's size (`NativeVisibleSize`) — a 360-row video padded to 368 keeps its picture to its
  bottom row, pinned by a test. Below 0.9 of the frames' size only, × 1.25 with an Animations motion, MP4 only (the
  GIF out of scope), cells only. The reader is reopened once the canvas is known; the first frame, decoded already,
  stays full. A size the processor refuses opens the frames at their own size.
- **Two composers**: GDI+ refuses a bitmap drawn from two threads at once ("Object is currently in use elsewhere"):
  each composer but the first draws its own copies of the stills and frozen pages, made before they start; a decoded
  frame shown by several frames is locked while drawn — two consecutive frames sharing one wait for each other. The
  canvases come from a pool of 4 (`CanvasPool`), the composers waiting for one: the frames composed out of order
  never pile up. `FramePipeline` takes the number of transformers and puts their results back in order.
- **Measured** (the 1080p test video, 600 frames; the 7-minute video was removed from the temp folder by the normal
  instance's start, not downloaded again):

  | Canvas | Background | Composers | Frames / s |
  |---|---|---|---|
  | 664 × 444 (decoded small) | automatic color, green borders | 1 | 134.5 |
  | 664 × 444 (decoded small) | automatic color, green borders | 2 | 145.0 |
  | 1920 × 1004 (decoded full) | automatic color, green borders | 1 | 28.1 |
  | 1920 × 1004 (decoded full) | automatic color, green borders | 2 | 31.0 |
  | 664 × 444 | Corner pixel | 1 | 36.0 |

  The second composer gains ~10 %: GDI+ serialises much of its drawing. The user's export — 664 × 445, a 2:25 trim
  — is then ~30 s on the test video, its real cost bound by decoding the 1080p H.264 itself.
- **Found, out of scope**: the Background's extending fills (Corner pixel, Miter, Background corners) cost ~18 ms a
  frame whatever the canvas — the cell's pixels filled and painted through a bitmap at every frame — the stage the
  export waits for when they are on. Q12.

### Iteration 9 — 2026-11-21 — ⚙️ Post-implementation — Merged with main

User: bring `main` into the branch, then merge (86 commits on `main` meanwhile: the surface cascade, the settings menu
grouping, the exe size work). Four files in conflict, both sides kept — the texts, `MixedSound`'s windows beside
`VideoEncoding` —, the output readout and the export choices reading the video length through `VideoLengthNow`, so the
surface cascade counts. The surface cascade's export (`GridExport.RenderSequence`) takes the encoder choice and its
quality-vs-speed, the CPU taking over a failing GPU, and the time left; it keeps its own loop — 30 fps, one frame at a
time, full-size decoding — and its exports keep no throughput. Q13 asked. 294 tests passing.


---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | 4, 5, 6–8 | 2026-11-20 | The seek before the first frame, decoding at the drawn size, two composers (6–8); pipeline, native copies, reused bitmaps, the Background drawn once, GPU encoder, levels, frame rate, estimates, menus, readout, time left; the writer's 250 ms |
| Unit tests | 4, 5, 8 | 2026-11-20 | `FramePipelineTests`, `GridExportTests`, `CompositorBackgroundTests`, `ExportChoiceTests`, `ExportDurationEstimateTests` — 33 + 14 passing |
| README (+ `.fr`) | 4 | 2026-11-20 | § Animated content: the readout's duration, the two submenus, the time left; the features line |
| SHORTCUTS | — | — | Not applicable — no key or mouse gesture |
| GLOSSARY (+ `.fr`) | 4 | 2026-11-20 | Video encoder, Speed / quality level, Export duration, Trial render; Output readout |
| RULES | 4, 5, 8 | 2026-11-20 | § Export Speed (new; two composers, decoding small, the seek), § Export Memory, § Output Readout |

---

## Q&A Log

| # | Question | Answer | Date |
|---|---|---|---|
| 1 | Which grid is slow in the typical case? | One video alone | 2026-11-20 |
| 2 | Which output is concerned? | MP4 (Copy and Save) | 2026-11-20 |
| 3 | What may be traded for speed? | Everything, each one a choice of the user's — GPU encoder, a speed / quality setting, and gains leaving the file unchanged — with an estimate of the final duration / size for the choice made | 2026-11-20 |
| 4 | Simple, or tricky and long? | Simple — one scout pass | 2026-11-20 |
| 5 | Q1 — Where are the encoder and the speed / quality chosen? | The Copy ▾ / Save ▾ menus | 2026-11-20 |
| 6 | Q2 — Which speed / quality levels, and which default? | Three levels, Quality the default | 2026-11-20 |
| 7 | Q3 — The encoder's default? | Auto | 2026-11-20 |
| 8 | Q4 — How is the duration estimated? | Both: previous exports' throughput, a trial render without one | 2026-11-20 |
| 9 | Q5 — Fixed 30 fps or the source's rate? | By level: Quality 30 fps, Balanced and Fast the source's | 2026-11-20 |
| 10 | Q6 — Show the time left during the export? | Yes, elapsed and left | 2026-11-20 |
| 11 | Q7 — Where is the estimate shown? | Each ▾ choice, the output readout, its tooltip | 2026-11-20 |
| 12 | Q8 — How do the ▾ menus hold the choices? | Checked settings, remembered, shared by Copy and Save | 2026-11-20 |
| 13 | Q11 / Q9 — Decode at the drawn size, compose on two threads? | Both | 2026-11-20 |

---

*Last updated: 2026-11-20*
