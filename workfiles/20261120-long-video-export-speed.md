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

The memory probe also times each stage — decode, compose, hand over, encode wait — summed over the
export, written to the Debug log `fusion-<stamp>.log` and to `GridExport.Result`. A reference export
(one long video, Background + Borders, 1920 px) is measured before and after each step below.

### 2. Gains That Keep the Same File (always on)

| # | Gain | Output |
|---|---|---|
| A | **A pipeline of three threads** — decode ahead, compose, encode — joined by bounded queues (a few frames each, § Export Memory's budget kept), so the stages run at once | Identical |
| B | **Decode into reused bitmaps**: a small pool of canvas-independent frame bitmaps instead of a new one per frame | Identical |
| C | **One copy into the MF buffer**: `Buffer.MemoryCopy` per row (or one block when strides match), no managed array | Identical |
| D | **The Background's intermediate image kept per frame**: the image scaled once into the cell-sized bitmap, then that bitmap drawn over the extended edges instead of scaling the source a second time — to verify pixel for pixel | Identical (verified) |
| E | **Hardware-assisted decode** (`MF_SOURCE_READER_D3D_MANAGER` + DXVA) when available, the software path otherwise | Identical frames expected — verified on the reference export; kept out if not |

### 3. Choices That Trade Quality for Speed (the user's)

| Choice | Effect |
|---|---|
| **Encoder** — **Auto** (the default), CPU or GPU | GPU: the hardware H.264 encoder (`MF_READWRITE_ENABLE_HARDWARE_TRANSFORMS`, the D3D manager, NV12 input) — much faster, quality at equal bitrate a little different. CPU: today's software encoder. **Auto**: the GPU when there is one, the CPU otherwise — and the CPU when the GPU encoder fails to open |
| **Speed / quality** — **Quality** (the default), **Balanced**, **Fast** | **Quality**: today's file. **Balanced** and **Fast** give up, step by step: the encoder's quality-vs-speed (`CODECAPI_AVEncCommonQualityVsSpeed`), then the composition's `fast` path (bilinear, `HighSpeed`) — the exact split set on the reference export's measures. **Frame rate**: Quality keeps 30 fps; Balanced and Fast follow the source video's rate (a 25 fps source → a 25 fps file), 30 fps at most, 30 fps for a grid without a video |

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
- **Shown** (user, 2026-11-20): on **each choice of the ▾ menus** — its estimated duration and size,
  so the levels and encoders compare side by side —, in the **output readout** — the duration added,
  `MP4 · ≈ 412 MB · ≈ 3 min · 1920 × 1080` — and the detail in its **tooltip** (the encoder actually used,
  where the estimate comes from: measured exports or a trial render).
- **During the export**: the elapsed time and the **time left**, recomputed as it goes, next to the
  progress.

---

## Test Impact

| Behaviour to pin | Test file | Create / Update |
|---|---|---|
| The pipelined export gives the same frames as the sequential one (a short synthetic video, Background + Borders) | `tests/ImageGridFusion.Tests/Imaging/GridExportTests.cs` | Create |
| The Background drawn from the reused intermediate image is pixel-identical to today's drawing (each extending fill) | `tests/ImageGridFusion.Tests/Composition/CompositorBackgroundTests.cs` | Create |
| The encoder setting picks the GPU encoder when asked and available, the CPU one otherwise — and falls back to CPU when the GPU one fails to open | `tests/ImageGridFusion.Tests/Imaging/VideoEncoderTests.cs` | Create |
| The duration estimate: from the kept throughput scaled by the canvas's pixels, the trial render used only without one | `tests/ImageGridFusion.Tests/Composition/ExportDurationEstimateTests.cs` | Create |
| The frame rate per level: 30 fps for Quality, the source's (30 at most) for Balanced and Fast | `tests/ImageGridFusion.Tests/Composition/AnimationTests.cs` | Update |
| The settings round-trip (`AppSettings`) | `tests/ImageGridFusion.Tests/UI/AppSettingsTests.cs` | Create |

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

---

## Implementation Log

| Step | Iteration | Date | Notes |
|---|---|---|---|
| Code | | | |
| Unit tests | | | |
| README (+ `.fr`) | | | |
| SHORTCUTS | | | Not applicable — no key or mouse gesture |
| GLOSSARY (+ `.fr`) | | | |
| RULES | | | |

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

---

*Last updated: 2026-11-20*
