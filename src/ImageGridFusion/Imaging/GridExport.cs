using System.Collections.Concurrent;
using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ImageGridFusion.Composition;

namespace ImageGridFusion.Imaging;

/// <summary>
/// Exports a grid holding animated content: as an MP4 video or a looping GIF of every source playing
/// from the starting point of its frames effect, a frozen one showing its frame; or, with nothing
/// playing, as a still of the page each source shows. A cell whose Animations effect is on moves in the
/// video, from its starting state at the first frame, and shows that state in a still. With a
/// soundtrack, a grid of stills is exported as an MP4 video as long as it. With the Cascade on, the
/// videos and animated GIFs play their turns one after the other (<see cref="CascadeSchedule"/>).
/// </summary>
internal static partial class GridExport
{
    /// <summary>
    /// What to export, captured on the UI thread: still images copied, animated sources referenced —
    /// the grid is locked while an export runs, so they stay alive.
    /// </summary>
    public sealed class Job : IDisposable
    {
        private Job(IReadOnlyList<Item> items, int cellCount, IReadOnlyList<LayerPlacement> layerPlaces, GridLayout? layout, double ratio, GridBorders? borders, IReadOnlyList<SourceImage> heard, Soundtrack? soundtrack, SoundFade? fade, SeamFade? seams, CascadeSchedule? cascade, int videoMaxSide, int stillMaxSide, GridBackground? background, Size? exact, VideoRange? range)
        {
            Items = items;
            this.CellCount = cellCount;
            this.LayerPlaces = layerPlaces;
            Layout = layout;
            Ratio = ratio;
            Borders = borders;
            Fade = fade;
            this.Seams = seams;
            this.Cascade = cascade;
            this.VideoMaxSide = videoMaxSide;
            this.StillMaxSide = stillMaxSide;
            this.Background = background;
            this.Exact = exact;

            // In the cascade, a content taking part counts by its turn, the others by their loops beside it.
            var beside = items
                .Select((item, i) => Animation.LoopOf(cascade?.Has(i) == true ? TimeSpan.Zero : item.Loop, item.Look))
                .DefaultIfEmpty(TimeSpan.Zero)
                .Max();
            var grid = cascade is not null && cascade.Length > beside ? cascade.Length : beside;
            Length = Animation.VideoLength(grid, soundtrack, range);
            this.Start = Animation.VideoStart(Animation.NaturalLength(grid, soundtrack), range);

            // The soundtrack loops on its part, or plays it once, cut where the video ends; in the cascade, a video is
            // heard during its turn only. Every sound begins where the range does (workfiles/20261106-video-range.md).
            var start = this.Start;
            var sounds = heard.Select(i =>
            {
                int index = items.ToList().FindIndex(item => item.Image == i);
                return cascade is not null && cascade.Has(index)
                    ? new MixedSound(i.FilePath!, i.LoopLength, i.StartTime, i.Look.SoundGain, i.PlayedFrom, cascade.TurnAt(index), cascade.Length, i.Speed, At: start)
                    : new MixedSound(i.FilePath!, i.LoopLength, i.StartTime, i.Look.SoundGain, i.PlayedFrom, Speed: i.Speed, At: start);
            });
            Sounds = (soundtrack is null ? sounds : sounds.Append(new MixedSound(soundtrack.Path, soundtrack.PlayedLength, TimeSpan.Zero, soundtrack.Level, soundtrack.From, At: start, Once: !soundtrack.Loops))).ToList();
        }

        /// <summary>The cells, then the layers over them (<see cref="CellCount"/> tells them apart): every content that plays or shows.</summary>
        public IReadOnlyList<Item> Items { get; }

        /// <summary>How many of the <see cref="Items"/> are cells; the others are the layers, in their stacking order.</summary>
        public int CellCount { get; }

        /// <summary>Where each layer stands on the grid, the first one for item <see cref="CellCount"/>.</summary>
        public IReadOnlyList<LayerPlacement> LayerPlaces { get; }

        /// <summary>The cells' layout; <c>null</c> for a grid holding layers only.</summary>
        public GridLayout? Layout { get; }

        /// <summary>The canvas's width ÷ height, the output format's as the export started — the free one as computed then.</summary>
        public double Ratio { get; }

        /// <summary>The borders drawn on the grid; <c>null</c> while they are off.</summary>
        public GridBorders? Borders { get; }

        /// <summary>The fade of the mixed sounds, in at the start of the video and out at its end; <c>null</c> while it is off.</summary>
        public SoundFade? Fade { get; }

        /// <summary>The seams fading the cells' flat fills into each other; <c>null</c> while they are off.</summary>
        public SeamFade? Seams { get; }

        /// <summary>The turns of the Cascade; <c>null</c> while it is off.</summary>
        public CascadeSchedule? Cascade { get; }

        /// <summary>The fill under the whole canvas (workfiles/20260926-forced-background.md); <c>null</c> while the Grid background is off.</summary>
        public GridBackground? Background { get; }

        /// <summary>
        /// The longer side the canvas of a video export is clamped to: the Video size setting as the export
        /// started (workfiles/20261010-optimisation-lack-of-memory.md § 2.3). A still reads <see cref="StillMaxSide"/>.
        /// </summary>
        public int VideoMaxSide { get; }

        /// <summary>
        /// The longer side the canvas of a still is clamped to: <see cref="CanvasSizer.MaxLongSide"/>, or a
        /// PNG max size entry's, or a JPEG for sharing's (workfiles/20261015-png-native-resolution.md).
        /// </summary>
        public int StillMaxSide { get; }

        /// <summary>
        /// The Custom format's exact pixels as the export started, every canvas that size reduced to its cap
        /// (<see cref="CanvasSizer.Exactly"/>); <c>null</c> for the native size (workfiles/20261104-custom-output-format.md).
        /// </summary>
        public Size? Exact { get; }

        /// <summary>The sounds mixed into the video: each from the starting point of its video, at its volume; the soundtrack last.</summary>
        public IReadOnlyList<MixedSound> Sounds { get; }

        /// <summary>
        /// Length of the video (<see cref="Animation.VideoLength(TimeSpan, Soundtrack?, VideoRange?)"/>): the range's when one
        /// is set; else the longest loop, motion cycles included; with a soundtrack and no loop, the soundtrack's part.
        /// </summary>
        public TimeSpan Length { get; }

        /// <summary>The grid's time the video's first frame shows: the range's start, 0 without one (workfiles/20261106-video-range.md).</summary>
        public TimeSpan Start { get; }

        /// <summary>
        /// The grid as it stands, at its <paramref name="ratio"/>, with its <paramref name="borders"/>,
        /// <paramref name="soundtrack"/> mixed over its sounds when one is on, the mix faded by
        /// <paramref name="fade"/> when it is on, the cells' fills faded by <paramref name="seams"/>, and the
        /// videos playing one after the other with <paramref name="cascade"/> when it is on; a video export's
        /// canvas clamped to <paramref name="videoMaxSide"/>, a still's to <paramref name="stillMaxSide"/>; the
        /// <paramref name="layers"/> over everything, playing beside the cells, never taking a turn in the cascade; the
        /// Grid <paramref name="background"/> under everything when it is on; the canvas the Custom format's
        /// <paramref name="exact"/> pixels when they are on; the video the part <paramref name="range"/> of the grid's
        /// timeline when one is set.
        /// </summary>
        public static Job Capture(IReadOnlyList<SourceImage> images, GridLayout? layout, double ratio, GridBorders? borders, Soundtrack? soundtrack = null, SoundFade? fade = null, SeamFade? seams = null, VideoCascade? cascade = null, int videoMaxSide = CanvasSizer.MaxSharedLongSide, int stillMaxSide = CanvasSizer.MaxLongSide, GridLayers? layers = null, GridBackground? background = null, Size? exact = null, VideoRange? range = null)
        {
            var layered = layers?.Items ?? [];
            var contents = images.Concat(layered.Select(l => l.Image)).ToList();

            // The Grid background's image last, after the layers (workfiles/20261104-grid-background-image.md § Playback).
            if (background?.Image is { } backgroundImage)
            {
                contents.Add(backgroundImage.Image);
            }
            return new(
                contents.Select(ItemOf).ToList(),
                images.Count,
                [.. layered.Select(l => l.Place)],
                layout,
                ratio,
                borders,
                Animation.Heard(contents),
                soundtrack,
                fade,
                seams,
                cascade is null ? null : CascadeSchedule.Of(images, cascade),
                videoMaxSide,
                stillMaxSide,
                background,
                exact,
                range);
        }

        private static Item ItemOf(SourceImage i) => i.Plays
            ? new Item(null, i.BandColor, i.DrawnPages, i.LoopLength, i.DrawnLook, i.Page, i.StartTime, i.PlayedFrom, i.Sharpening, i.Sharpens) { Image = i, Speed = i.Speed }
            : i.IsAnimated
            ? new Item(null, i.BandColor, i.DrawnPages, TimeSpan.Zero, i.DrawnLook, i.StartPage, TimeSpan.Zero, Sharpening: i.Sharpening, Sharpens: i.Sharpens)
            : new Item(new Bitmap(i.DrawnBitmap), i.BandColor, null, TimeSpan.Zero, i.DrawnLook, 0, TimeSpan.Zero, Sharpening: i.Sharpening, Sharpens: i.Sharpens);

        /// <summary>
        /// The MP4's frame rate at <paramref name="level"/> (<see cref="ExportChoice.FrameRateFor"/>): its playing contents'
        /// own rates at their speeds, a motion asking for 30 fps.
        /// </summary>
        public FrameRate FrameRateFor(ExportLevel level) =>
            ExportChoice.FrameRateFor(level, this.Items
                .Where(i => i.Plays || i.Look.Motion is not null)
                .Select(i => new PlayingContent(i.Plays ? i.Source?.FrameRate : null, i.Speed, i.Look.Motion is not null)));

        /// <summary>The cells' part of <paramref name="frames"/>, one per item.</summary>
        public ArraySegment<Frame> Cells(Frame[] frames) => new(frames, 0, this.CellCount);

        /// <summary>The layers' frames, written into <paramref name="layers"/> from <paramref name="frames"/>, one per item.</summary>
        public void Layers(Frame[] frames, LayerFrame[] layers)
        {
            for (int i = 0; i < layers.Length; i++)
            {
                layers[i] = new LayerFrame(frames[this.CellCount + i], this.LayerPlaces[i]);
            }
        }

        /// <summary>The Grid background's image as drawn, its frame the item after the layers'; <c>null</c> without one.</summary>
        public BackgroundFrame? BackgroundImage(Frame[] frames) =>
            this.Background?.Image is { } image && this.CellCount + this.LayerPlaces.Count < frames.Length
                ? new BackgroundFrame(frames[this.CellCount + this.LayerPlaces.Count], image.Placement, image.Opacity)
                : null;

        /// <summary>
        /// Content time the cell at <paramref name="index"/> shows at <paramref name="time"/> of the video:
        /// where its turn of the cascade has brought it, else where its own loop has.
        /// </summary>
        public TimeSpan ContentTime(int index, TimeSpan time)
        {
            var item = this.Items[index];
            return this.Cascade is { } cascade && cascade.Has(index)
                ? item.ContentTime(cascade.Played(index, time))
                : item.ContentTime(time);
        }

        public void Dispose()
        {
            foreach (var item in Items)
            {
                item.Still?.Dispose();
            }
        }
    }

    /// <summary>
    /// A cell: a still copy, or an animated source with its loop, the page it shows and where it
    /// starts playing, and the effects on the image. A frozen source has no loop: its page is a still.
    /// The loop is the part its frames effect leaves to play, beginning at <paramref name="From"/> in
    /// the content (workfiles/20261008-video-trim.md), on the video's clock: played at
    /// <see cref="Speed"/> (workfiles/20260926-frames-speed.md).
    /// </summary>
    public sealed record Item(Bitmap? Still, BandColor BandColor, PageSource? Source, TimeSpan Loop, ImageLook Look, int Page, TimeSpan Start, TimeSpan From = default, double Sharpening = 1, bool Sharpens = false)
    {
        public bool Plays => Source is not null && Loop > TimeSpan.Zero;

        /// <summary>The playing image the cell was captured from, to find its sound; <c>null</c> for a still.</summary>
        public SourceImage? Image { get; init; }

        /// <summary>The frames effect's speed it plays at.</summary>
        public double Speed { get; init; } = 1;

        /// <summary>Content time shown at <paramref name="time"/> of the video.</summary>
        public TimeSpan ContentTime(TimeSpan time) => this.From + Animation.AtSpeed(Animation.LoopTime(this.Start + time, this.Loop), this.Loop, this.Speed);
    }

    /// <summary>
    /// The first frame of a cell: its still, the frame at its starting point, or its frozen page —
    /// owned by the caller unless it is the still. Opens the reader of a playing source.
    /// </summary>
    internal static Frame FirstFrame(Item item, bool play, out AnimationReader? reader)
    {
        reader = null;
        if (item.Source is null)
        {
            return new Frame(item.Still!, item.BandColor, item.Look, Sharpening: item.Sharpening, Sharpens: item.Sharpens);
        }

        if (!play || !item.Plays)
        {
            var page = item.Source.Render(item.Page);
            try
            {
                return new Frame(page, BandColor.Of(page), item.Look, Sharpening: item.Sharpening, Sharpens: item.Sharpens);
            }
            catch
            {
                // Its band color failing, the page is disposed rather than leaked.
                page.Dispose();
                throw;
            }
        }

        reader = item.Source.OpenAnimation();
        var first = reader.FrameAt(item.ContentTime(TimeSpan.Zero)) ?? throw new InvalidOperationException("A source has no frame to show.");
        return new Frame(first, item.BandColor, item.Look, Sharpening: item.Sharpening, Sharpens: item.Sharpens);
    }

    /// <summary>The file an animated export writes.</summary>
    public enum Format
    {
        /// <summary>H.264 video with the mixed sounds.</summary>
        Mp4,

        /// <summary>Animated GIF looping forever, silent.</summary>
        Gif,
    }

    /// <summary>
    /// What an export produced: the files whose sound was mixed in, the ones left out, their sound not
    /// re-encodable, and the most private memory the process held while it ran, sampled every few frames
    /// (<see cref="MemoryProbe"/>; 0 for a still); for an animated export, its frame rate, how long it took, each
    /// stage's busy time, and whether the GPU encoder wrote it — or failed, the CPU's writing it instead
    /// (workfiles/20261120-long-video-export-speed.md).
    /// </summary>
    public sealed record Result(Size Size, TimeSpan Length, int Frames, IReadOnlyList<string> MixedSounds, IReadOnlyList<string> FailedSounds, long PeakPrivateBytes = 0)
    {
        /// <summary>The video's frame rate.</summary>
        public FrameRate Rate { get; init; } = FrameRate.Default;

        /// <summary>The time the frames took, from the encoder created to the file completed.</summary>
        public TimeSpan Elapsed { get; init; }

        /// <summary>Each stage's busy time; <c>null</c> for a still.</summary>
        public PipelineTimes? Times { get; init; }

        /// <summary>Whether the GPU's hardware encoder wrote the video.</summary>
        public bool UsedGpu { get; init; }

        /// <summary>Whether the GPU encoder was asked for and failed, the CPU's writing the video instead.</summary>
        public bool GpuFailed { get; init; }
    }

    /// <summary>Decoded frames queued ahead of the composition, and composed canvases queued ahead of the encoder.</summary>
    private const int DecodeAhead = 2;
    private const int ComposeAhead = 1;

    /// <summary>The frames composed at once, each on its own thread (workfiles/20261120-long-video-export-speed.md, Iteration 7).</summary>
    private const int Composers = 2;

    /// <summary>
    /// Below this scale of its frames as drawn, a video is decoded at the size it is drawn at; above, at its own
    /// (Iteration 7). An Animations motion zooms in by up to 20 %: its frames decoded that much larger.
    /// </summary>
    private const double ReducedDecodeBelow = 0.9;
    private const double MotionMargin = 1.25;

    /// <summary>
    /// Writes the animation to <paramref name="path"/> in <paramref name="format"/>, as long as the longest loop, the
    /// others starting over — or, for a grid of stills with a soundtrack, as long as the soundtrack. The canvas is sized
    /// once, from the frames at the start. An MP4 follows <paramref name="choice"/>: its frame rate, its encoder — the
    /// GPU's when <paramref name="gpu"/>, the CPU's taking over when it fails — and its quality-vs-speed
    /// (workfiles/20261120-long-video-export-speed.md); a GIF is written at 30 fps as before. Decoding, composing
    /// and encoding run at once (<see cref="FramePipeline"/>). Blocks: meant to run off the UI thread. Deletes the
    /// incomplete file when cancelled or failing. With <paramref name="logPath"/>, the memory probe logs there what the
    /// export holds as it goes, and each stage's time at the end.
    /// </summary>
    public static Result RenderAnimation(Job job, Format format, string path, IProgress<double>? progress, CancellationToken cancellation, string? logPath = null, ExportChoice? choice = null, bool gpu = false)
    {
        choice ??= ExportChoice.Default;
        bool video = format == Format.Mp4;
        try
        {
            return Render(job, format, path, progress, cancellation, logPath, choice, video && gpu, maxFrames: null);
        }
        catch (Exception e) when (video && gpu && e is COMException or InvalidOperationException && !cancellation.IsCancellationRequested)
        {
            // The GPU's encoder refused the stream, or failed while writing: the CPU's writes the whole video again.
            TryDelete(path);
            return Render(job, format, path, progress, cancellation, logPath, choice, gpu: false, maxFrames: null) with { GpuFailed = true };
        }
    }

    /// <summary>
    /// Renders the first <paramref name="frames"/> frames of the MP4 with <paramref name="choice"/> into
    /// <paramref name="path"/>, silent, then deletes it: what a trial render measures, standing in for an export while
    /// none was measured with that choice (workfiles/20261120-long-video-export-speed.md § The Estimate).
    /// </summary>
    public static Result TrialRender(Job job, string path, ExportChoice choice, bool gpu, int frames, CancellationToken cancellation)
    {
        try
        {
            return Render(job, Format.Mp4, path, null, cancellation, null, choice, gpu, frames);
        }
        finally
        {
            TryDelete(path);
        }
    }

    private static Result Render(Job job, Format format, string path, IProgress<double>? progress, CancellationToken cancellation, string? logPath, ExportChoice choice, bool gpu, int? maxFrames)
    {
        bool video = format == Format.Mp4;
        var readers = new AnimationReader?[job.Items.Count];
        var current = new Frame[job.Items.Count];
        var held = new SharedFrame?[job.Items.Count];
        CanvasPool? canvases = null;
        var copies = new List<Bitmap>();
        IFrameEncoder? encoder = null;
        bool finished = false;
        using var probe = new MemoryProbe(logPath);
        try
        {
            for (int i = 0; i < job.Items.Count; i++)
            {
                current[i] = FirstFrame(job.Items[i], play: true, out readers[i]);
            }

            probe.Sample(0, null, "readers open");

            // The layers never size the canvas.
            var sizing = new LayerFrame[job.LayerPlaces.Count];
            job.Layers(current, sizing);
            var canvas = Animation.EvenSize(CanvasSizer.For(job.Cells(current), job.Layout, job.Ratio, job.Borders, job.VideoMaxSide, sizing, job.BackgroundImage(current), job.Exact));
            var rate = video ? job.FrameRateFor(choice.Level) : FrameRate.Default;
            if (video)
            {
                ReduceDecoding(job, readers, current, canvas);
            }

            // Each playing source's frame is shared by the frames showing it, the decoding stage holding the newest.
            for (int i = 0; i < readers.Length; i++)
            {
                if (readers[i] is { } reader)
                {
                    held[i] = new SharedFrame(current[i].Bitmap, reader);
                }
            }

            canvases = new CanvasPool(canvas, Composers + ComposeAhead + 1);

            // GDI+ draws a bitmap from one thread at a time: each composer but the first draws its own copy of the
            // frames every frame shows — the stills, a frozen page —, made here, before they start.
            var stills = new Bitmap?[Composers][];
            for (int c = 0; c < Composers; c++)
            {
                stills[c] = new Bitmap?[current.Length];
                for (int i = 0; i < current.Length; i++)
                {
                    if (held[i] is null && current[i].Bitmap is { } still)
                    {
                        stills[c][i] = c == 0 ? still : Copy(still, copies);
                    }
                }
            }

            int composers = -1;
            using var composer = new ThreadLocal<int>(() => Interlocked.Increment(ref composers) % Composers);
            encoder = video
                ? VideoEncoder.Create(path, canvas, job.Length, maxFrames is null ? job.Sounds : [], job.Fade, new VideoEncoding(gpu, choice.QualityVsSpeed, rate))
                : GifEncoder.Create(path, canvas);
            probe.Sample(0, encoder, $"encoder created, canvas {canvas.Width} x {canvas.Height}, {rate.PerSecond:0.###} fps, {(encoder is VideoEncoder { UsesGpu: true } ? "GPU" : "CPU")}, {choice.Level}");

            // The frames' time, the encoder's opening left out: a trial's few frames measure the export's pace.
            var clock = Stopwatch.StartNew();

            // The contents and the motions on the grid's clock, from the range's start; the encoders on the video's own.
            int count = rate.FrameCount(job.Length);
            if (maxFrames is { } most)
            {
                count = Math.Min(count, most);
            }

            var times = new PipelineTimes();
            var writer = encoder;
            var pool = canvases;
            FramePipeline.Run(
                count,
                k => Decode(job, readers, current, held, k, rate),
                (_, step, stop) => Compose(job, step, stills[composer.Value], canvas, pool, stop),
                (k, composed) =>
                {
                    try
                    {
                        var at = rate.FrameTime(k);
                        writer.WriteFrame(composed, at, rate.FrameTime(k + 1) - at);
                    }
                    finally
                    {
                        pool.Give(composed);
                    }

                    if ((k + 1) % MemoryProbe.EveryFrames == 0)
                    {
                        probe.Sample(k + 1, writer);
                    }

                    progress?.Report((k + 1) / (double)count);
                },
                step => step.Release(),
                pool.Give,
                DecodeAhead,
                ComposeAhead,
                times,
                cancellation,
                Composers);

            long finishing = Stopwatch.GetTimestamp();
            encoder.Finish();
            times.AddConsume(Stopwatch.GetElapsedTime(finishing));
            var elapsed = clock.Elapsed;
            probe.Sample(count, encoder, "finished");
            probe.Times(times, elapsed, count);
            finished = true;
            var result = encoder is VideoEncoder written
                ? new Result(canvas, job.Length, count, written.MixedSounds, written.FailedSounds, probe.PeakPrivateBytes) { UsedGpu = written.UsesGpu }
                : new Result(canvas, job.Length, count, [], [], probe.PeakPrivateBytes);
            return result with { Rate = rate, Elapsed = elapsed, Times = times };
        }
        finally
        {
            encoder?.Dispose();
            for (int i = 0; i < readers.Length; i++)
            {
                // A playing source's last frame given back before its reader goes; a frozen one's page disposed.
                if (held[i] is { } last)
                {
                    last.Release();
                }
                else if (job.Items[i].Source is not null)
                {
                    current[i].Bitmap?.Dispose();
                }

                readers[i]?.Dispose();
            }

            canvases?.Dispose();
            copies.ForEach(c => c.Dispose());
            if (!finished)
            {
                TryDelete(path);
            }
        }
    }

    /// <summary>
    /// Reopens the reader of each video playing in a cell drawn smaller than its frames — the canvas reduced, a small
    /// cell — so its frames are decoded at about the size they are drawn at, never larger than their own
    /// (workfiles/20261120-long-video-export-speed.md, Iteration 7). The first frames, decoded already, stay as they are.
    /// </summary>
    private static void ReduceDecoding(Job job, AnimationReader?[] readers, Frame[] current, Size canvas)
    {
        if (job.Layout is not { } layout)
        {
            return;
        }

        var cells = Compositor.Cells(layout, canvas, job.Borders);
        for (int i = 0; i < job.CellCount && i < cells.Length; i++)
        {
            if (readers[i] is null || job.Items[i].Source is not { FrameRate: not null } source)
            {
                continue;
            }

            double scale = CanvasSizer.DrawnScale(cells[i], current[i].Sizing) * (job.Items[i].Look.Motion is not null ? MotionMargin : 1);
            if (scale > 0 && scale < ReducedDecodeBelow)
            {
                readers[i]!.Dispose();
                readers[i] = source.OpenAnimation(scale);
            }
        }
    }

    /// <summary>
    /// A decoded frame, shared by the frames showing it: given back to its reader once the decoding stage has moved
    /// past it and the last frame showing it is composed — never earlier, two frames being composed at once.
    /// </summary>
    private sealed class SharedFrame(Bitmap bitmap, AnimationReader reader)
    {
        // Locked while a composer draws it: GDI+ draws a bitmap from one thread at a time.
        // The decoding stage's hold, then one per frame showing it.
        private int _holds = 1;

        public Bitmap Bitmap { get; } = bitmap;

        public void Hold() => Interlocked.Increment(ref this._holds);

        public void Release()
        {
            if (Interlocked.Decrement(ref this._holds) == 0)
            {
                reader.Recycle(this.Bitmap);
            }
        }
    }

    /// <summary>
    /// A frame's contents, as the decoding stage hands them to the composition: every cell's frame at the time shown,
    /// and, per item, the shared frame it holds — <c>null</c> for a still or a frozen page.
    /// </summary>
    private sealed record Step(Frame[] Frames, SharedFrame?[] Holds)
    {
        /// <summary>Lets go of the shared frames: the frame composed, or dropped.</summary>
        public void Release()
        {
            for (int i = 0; i < this.Holds.Length; i++)
            {
                this.Holds[i]?.Release();
                this.Holds[i] = null;
            }
        }
    }

    /// <summary>
    /// Decodes frame <paramref name="k"/>: each playing source's frame at its time, replacing its previous one in
    /// <paramref name="current"/> and <paramref name="held"/> — the decoding stage's own — when it changed.
    /// </summary>
    private static Step Decode(Job job, AnimationReader?[] readers, Frame[] current, SharedFrame?[] held, int k, FrameRate rate)
    {
        var time = job.Start + rate.FrameTime(k);
        for (int i = 0; (k > 0 || job.Start > TimeSpan.Zero) && i < readers.Length; i++)
        {
            if (readers[i] is { } reader && reader.FrameAt(job.ContentTime(i, time)) is { } next)
            {
                held[i]?.Release();
                held[i] = new SharedFrame(next, reader);
                current[i] = current[i] with { Bitmap = next };
            }
        }

        // The motions of the Animations effects, on the video's clock.
        var frames = new Frame[current.Length];
        var holds = new SharedFrame?[current.Length];
        for (int i = 0; i < current.Length; i++)
        {
            frames[i] = current[i] with { Time = time };
            if (held[i] is { } shared)
            {
                shared.Hold();
                holds[i] = shared;
            }
        }

        return new Step(frames, holds);
    }

    /// <summary>
    /// Composes a frame into a canvas of the pool — the stills drawn from <paramref name="stills"/>, the composer's own,
    /// each shared frame locked meanwhile, in the items' order so two composers never wait for each other in turn —,
    /// then lets go of the frames it showed.
    /// </summary>
    private static Bitmap Compose(Job job, Step step, Bitmap?[] stills, Size size, CanvasPool canvases, CancellationToken stop)
    {
        var locked = new List<SharedFrame>();
        try
        {
            var canvas = canvases.Take(stop);
            try
            {
                for (int i = 0; i < step.Frames.Length; i++)
                {
                    if (step.Holds[i] is { } shared)
                    {
                        Monitor.Enter(shared);
                        locked.Add(shared);
                    }
                    else if (stills[i] is { } still)
                    {
                        step.Frames[i] = step.Frames[i] with { Bitmap = still };
                    }
                }

                using var g = Graphics.FromImage(canvas);

                // Neither format keeps an alpha channel: a cell without background is flattened on white, cleared at
                // each frame so the previous one does not show through.
                g.Clear(Color.White);
                var layers = new LayerFrame[job.LayerPlaces.Count];
                job.Layers(step.Frames, layers);
                Compositor.Draw(g, job.Cells(step.Frames), job.Layout, size, job.Borders, job.Seams, layers: layers, background: job.Background, backgroundImage: job.BackgroundImage(step.Frames));
                return canvas;
            }
            catch
            {
                canvases.Give(canvas);
                throw;
            }
        }
        finally
        {
            for (int i = locked.Count - 1; i >= 0; i--)
            {
                Monitor.Exit(locked[i]);
            }

            step.Release();
        }
    }

    /// <summary>
    /// A copy of <paramref name="bitmap"/>'s pixels — a 32-bit one in its own format, copied row by row; another
    /// converted to 32-bit ARGB —, kept in <paramref name="copies"/> to be disposed. Never <see cref="Image.Clone"/>,
    /// which may leave both sharing their pixels.
    /// </summary>
    private static Bitmap Copy(Bitmap bitmap, List<Bitmap> copies)
    {
        var format = bitmap.PixelFormat;
        Bitmap copy;
        if (format is PixelFormat.Format32bppRgb or PixelFormat.Format32bppArgb or PixelFormat.Format32bppPArgb)
        {
            copy = new Bitmap(bitmap.Width, bitmap.Height, format);
            var area = new Rectangle(Point.Empty, bitmap.Size);
            var from = bitmap.LockBits(area, ImageLockMode.ReadOnly, format);
            try
            {
                var to = copy.LockBits(area, ImageLockMode.WriteOnly, format);
                try
                {
                    MediaFoundation.CopyImage(to.Scan0, to.Stride, from.Scan0, from.Stride, bitmap.Width * 4, bitmap.Height);
                }
                finally
                {
                    copy.UnlockBits(to);
                }
            }
            finally
            {
                bitmap.UnlockBits(from);
            }
        }
        else
        {
            copy = new Bitmap(bitmap);
        }

        copy.SetResolution(bitmap.HorizontalResolution, bitmap.VerticalResolution);
        copies.Add(copy);
        return copy;
    }

    /// <summary>
    /// The canvases the frames are composed into: at most a few, the composers' and the queue's, a composer waiting
    /// for one to be given back by the encoder — so frames composed out of order never pile up (§ Export Memory).
    /// </summary>
    private sealed class CanvasPool(Size size, int most) : IDisposable
    {
        private readonly SemaphoreSlim _room = new(most, most);
        private readonly ConcurrentQueue<Bitmap> _free = new();
        private readonly List<Bitmap> _all = [];

        public Bitmap Take(CancellationToken stop)
        {
            this._room.Wait(stop);
            if (this._free.TryDequeue(out var canvas))
            {
                return canvas;
            }

            try
            {
                canvas = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
            }
            catch
            {
                this._room.Release();
                throw;
            }

            lock (this._all)
            {
                this._all.Add(canvas);
            }

            return canvas;
        }

        public void Give(Bitmap canvas)
        {
            this._free.Enqueue(canvas);
            this._room.Release();
        }

        public void Dispose()
        {
            lock (this._all)
            {
                this._all.ForEach(c => c.Dispose());
            }

            this._room.Dispose();
        }
    }

    /// <summary>
    /// Renders the grid as a still, each animated source showing the page it shows in the preview.
    /// Blocks: meant to run off the UI thread.
    /// </summary>
    public static Bitmap RenderStill(Job job)
    {
        var frames = new Frame[job.Items.Count];
        var owned = new List<Bitmap>();
        try
        {
            for (int i = 0; i < job.Items.Count; i++)
            {
                var item = job.Items[i];
                if (item.Source is null)
                {
                    frames[i] = new Frame(item.Still!, item.BandColor, item.Look, Sharpening: item.Sharpening, Sharpens: item.Sharpens);
                    continue;
                }

                var frame = item.Source.Render(item.Page);
                owned.Add(frame);
                frames[i] = new Frame(frame, BandColor.Of(frame), item.Look, Sharpening: item.Sharpening, Sharpens: item.Sharpens);
            }

            var layers = new LayerFrame[job.LayerPlaces.Count];
            job.Layers(frames, layers);
            return Compositor.Render(job.Cells(frames), job.Layout, job.Ratio, job.Borders, job.Seams, job.StillMaxSide, layers, job.Background, job.BackgroundImage(frames), job.Exact);
        }
        finally
        {
            owned.ForEach(b => b.Dispose());
        }
    }

    private static void TryDelete(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Left behind: nothing more to do.
        }
    }

    /// <summary>
    /// Watches the process's memory during an animated export (workfiles/20261010-optimisation-lack-of-memory.md
    /// § 3): the peak goes into the result; given a log file, a line every <see cref="EveryFrames"/> frames —
    /// the frame, the private bytes, the managed heap, the writer's statistics — says which holder
    /// dominates: received − encoded climbing, the writer was queueing; private bytes high but flat, with
    /// a jump when the readers open, the per-video readers; climbing with a flat gap, a leak elsewhere.
    /// </summary>
    private sealed class MemoryProbe : IDisposable
    {
        public const int EveryFrames = 30;

        private readonly StreamWriter? _log;

        public MemoryProbe(string? logPath)
        {
            if (logPath is null)
            {
                return;
            }

            try
            {
                this._log = new StreamWriter(logPath, append: false);
                this._log.WriteLine("time\tframe\tprivate bytes\tmanaged bytes\treceived\tencoded\tprocessed\tqueued bytes\tsink requests\tnote");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // No log: the export goes on without it.
            }
        }

        /// <summary>The most private memory the process held at a sample.</summary>
        public long PeakPrivateBytes { get; private set; }

        /// <summary>Samples the memory at <paramref name="frame"/>, the writer's statistics read from <paramref name="encoder"/> when it is the video one.</summary>
        public void Sample(int frame, IFrameEncoder? encoder, string note = "")
        {
            using var process = Process.GetCurrentProcess();
            long privateBytes = process.PrivateMemorySize64;
            this.PeakPrivateBytes = Math.Max(this.PeakPrivateBytes, privateBytes);
            if (this._log is null)
            {
                return;
            }

            var statistics = (encoder as VideoEncoder)?.VideoStatistics;
            try
            {
                this._log.WriteLine(string.Join(
                    '\t',
                    DateTime.Now.ToString("HH:mm:ss.fff"),
                    frame,
                    privateBytes,
                    GC.GetTotalMemory(forceFullCollection: false),
                    statistics?.SamplesReceived.ToString() ?? "",
                    statistics?.SamplesEncoded.ToString() ?? "",
                    statistics?.SamplesProcessed.ToString() ?? "",
                    statistics?.ByteCountQueued.ToString() ?? "",
                    statistics?.OutstandingSinkSampleRequests.ToString() ?? "",
                    note));
                this._log.Flush();
            }
            catch (IOException)
            {
                // A line lost: the export goes on.
            }
        }

        /// <summary>
        /// Logs each stage's busy time against the whole run's (workfiles/20261120-long-video-export-speed.md § 1): the
        /// stage nearest the run's time is the one the export waits for.
        /// </summary>
        public void Times(PipelineTimes times, TimeSpan elapsed, int frames)
        {
            if (this._log is null)
            {
                return;
            }

            try
            {
                double perFrame(TimeSpan t) => frames > 0 ? t.TotalMilliseconds / frames : 0;
                this._log.WriteLine(
                    $"stages	{frames} frames in {elapsed.TotalSeconds:0.00} s ({(elapsed.TotalSeconds > 0 ? frames / elapsed.TotalSeconds : 0):0.0} fps)" +
                    $"	decode {times.Produce.TotalSeconds:0.00} s ({perFrame(times.Produce):0.0} ms/frame)" +
                    $"	compose {times.Transform.TotalSeconds:0.00} s ({perFrame(times.Transform):0.0} ms/frame)" +
                    $"	encode {times.Consume.TotalSeconds:0.00} s ({perFrame(times.Consume):0.0} ms/frame)");
                this._log.Flush();
            }
            catch (IOException)
            {
                // A line lost: the export goes on.
            }
        }

        public void Dispose() => this._log?.Dispose();
    }
}
