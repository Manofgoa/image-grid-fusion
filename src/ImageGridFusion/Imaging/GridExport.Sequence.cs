using System.Diagnostics;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using ImageGridFusion.Composition;

namespace ImageGridFusion.Imaging;

/// <summary>
/// The surface cascade's export (workfiles/20261106-surface-cascade.md § Export): the surfaces played one after the
/// other in one video, on one canvas — the largest surface's —, each surface's readers open during its span only, the
/// multi-surface layers drawn over every surface on the grid's clock, the sounds of a surface heard during its span, the
/// soundtrack across all.
/// </summary>
internal static partial class GridExport
{
    /// <summary>
    /// What to export, captured on the UI thread: one <see cref="Job"/> per surface, in their order — each captured
    /// without soundtrack, fade nor range —, the multi-surface layers apart, and what the whole video shares.
    /// </summary>
    public sealed class Sequence : IDisposable
    {
        /// <param name="surfaces">One job per surface, in their order.</param>
        /// <param name="shared">The multi-surface layers as a grid of layers only; <c>null</c> without any.</param>
        /// <param name="sharedShownOn">Per surface, whether its Layers are on: the multi-surface layers drawn over it then.</param>
        public Sequence(IReadOnlyList<Job> surfaces, Job? shared, IReadOnlyList<bool> sharedShownOn, SurfaceSchedule schedule, double ratio, int videoMaxSide, Size? exact, Soundtrack? soundtrack, SoundFade? fade, VideoRange? range)
        {
            this.Surfaces = surfaces;
            this.Shared = shared;
            this.SharedShownOn = sharedShownOn;
            this.Schedule = schedule;
            this.Ratio = ratio;
            this.VideoMaxSide = videoMaxSide;
            this.Exact = exact;
            this.Fade = fade;
            this.Length = Animation.VideoLength(schedule.Total, soundtrack, range);
            this.Start = Animation.VideoStart(Animation.NaturalLength(schedule.Total, soundtrack), range);

            // A surface's sounds heard during its span of every lap of the sequence, from its start — its cascade's turns
            // counted from there —; the multi-surface layers' on the grid's clock; the soundtrack last, across all.
            var sounds = new List<MixedSound>();
            for (int i = 0; i < surfaces.Count; i++)
            {
                sounds.AddRange(surfaces[i].Sounds.Select(s => s with
                {
                    At = this.Start,
                    WindowStart = schedule.StartOf(i),
                    WindowLength = schedule.Durations[i],
                    WindowPeriod = schedule.Total,
                }));
            }

            if (shared is not null)
            {
                sounds.AddRange(shared.Sounds.Select(s => s with { At = this.Start }));
            }

            if (soundtrack is not null)
            {
                sounds.Add(new MixedSound(soundtrack.Path, soundtrack.PlayedLength, TimeSpan.Zero, soundtrack.Level, soundtrack.From, At: this.Start, Once: !soundtrack.Loops));
            }

            this.Sounds = sounds;
        }

        public IReadOnlyList<Job> Surfaces { get; }

        public Job? Shared { get; }

        public IReadOnlyList<bool> SharedShownOn { get; }

        public SurfaceSchedule Schedule { get; }

        public double Ratio { get; }

        public int VideoMaxSide { get; }

        public Size? Exact { get; }

        public SoundFade? Fade { get; }

        public IReadOnlyList<MixedSound> Sounds { get; }

        /// <summary>What the video lasts: the range's when one is set, else the whole sequence — or the soundtrack's part when longer.</summary>
        public TimeSpan Length { get; }

        /// <summary>The grid's time the video's first frame shows: the range's start, 0 without one.</summary>
        public TimeSpan Start { get; }

        public void Dispose()
        {
            foreach (var job in this.Surfaces)
            {
                job.Dispose();
            }

            this.Shared?.Dispose();
        }
    }

    /// <summary>
    /// Writes the surfaces one after the other to <paramref name="path"/> in <paramref name="format"/>, 30 fps, as
    /// <see cref="RenderAnimation"/> writes one grid: a surface's readers opened when its span begins and closed when it
    /// ends, so only one surface's are open at a time. An MP4 is written by the encoder <paramref name="choice"/> asks
    /// for — the GPU's when <paramref name="gpu"/>, the CPU's writing it again when that one fails — at its
    /// quality-vs-speed, still at 30 fps and one frame at a time (workfiles/20261120-long-video-export-speed.md,
    /// Iteration 9). Blocks: meant to run off the UI thread.
    /// </summary>
    public static Result RenderSequence(Sequence sequence, Format format, string path, IProgress<double>? progress, CancellationToken cancellation, string? logPath = null, ExportChoice? choice = null, bool gpu = false)
    {
        choice ??= ExportChoice.Default;
        bool video = format == Format.Mp4;
        try
        {
            return RenderSurfaces(sequence, format, path, progress, cancellation, logPath, choice, video && gpu);
        }
        catch (Exception e) when (video && gpu && e is COMException or InvalidOperationException && !cancellation.IsCancellationRequested)
        {
            TryDelete(path);
            return RenderSurfaces(sequence, format, path, progress, cancellation, logPath, choice, false) with { GpuFailed = true };
        }
    }

    private static Result RenderSurfaces(Sequence sequence, Format format, string path, IProgress<double>? progress, CancellationToken cancellation, string? logPath, ExportChoice choice, bool gpu)
    {
        var shared = sequence.Shared;
        var sharedReaders = new AnimationReader?[shared?.Items.Count ?? 0];
        var sharedFrames = new Frame[sharedReaders.Length];
        var sharedLayers = new LayerFrame[shared?.LayerPlaces.Count ?? 0];
        Segment? segment = null;
        IFrameEncoder? encoder = null;
        bool finished = false;
        using var probe = new MemoryProbe(logPath);
        try
        {
            var canvas = Animation.EvenSize(SequenceCanvas(sequence));
            using var bitmap = new Bitmap(canvas.Width, canvas.Height, PixelFormat.Format32bppRgb);
            using var g = Graphics.FromImage(bitmap);
            encoder = format == Format.Gif
                ? GifEncoder.Create(path, canvas)
                : VideoEncoder.Create(path, canvas, sequence.Length, sequence.Sounds, sequence.Fade, new VideoEncoding(gpu, choice.QualityVsSpeed, FrameRate.Default));
            var clock = Stopwatch.StartNew();
            probe.Sample(0, encoder, $"encoder created, canvas {canvas.Width} x {canvas.Height}");
            for (int i = 0; i < sharedReaders.Length; i++)
            {
                sharedFrames[i] = FirstFrame(shared!.Items[i], play: true, out sharedReaders[i]);
            }

            int count = Animation.FrameCount(sequence.Length);
            for (int k = 0; k < count; k++)
            {
                cancellation.ThrowIfCancellationRequested();
                var at = Animation.FrameTime(k);
                var time = sequence.Start + at;
                int index = sequence.Schedule.IndexAt(time);
                var origin = sequence.Schedule.OriginAt(time);
                var local = time - origin;

                // A new span: the surface left closes its readers, the one beginning opens its own, from its start.
                bool opened = false;
                if (segment is null || segment.Index != index || segment.Origin != origin)
                {
                    segment?.Dispose();
                    segment = null;
                    segment = Segment.Open(sequence.Surfaces[index], index, origin, sharedLayers.Length);
                    opened = true;
                    probe.Sample(k, encoder, $"surface {index + 1} opened");
                }

                var job = segment.Job;
                for (int i = 0; (!opened || local > TimeSpan.Zero) && i < segment.Readers.Length; i++)
                {
                    if (segment.Readers[i]?.FrameAt(job.ContentTime(i, local)) is { } next)
                    {
                        segment.Frames[i].Bitmap.Dispose();
                        segment.Frames[i] = segment.Frames[i] with { Bitmap = next };
                    }
                }

                // A surface's motions inside its span, the multi-surface layers' on the grid's clock.
                for (int i = 0; i < segment.Frames.Length; i++)
                {
                    segment.Frames[i] = segment.Frames[i] with { Time = local };
                }

                for (int i = 0; i < sharedReaders.Length; i++)
                {
                    if ((k > 0 || sequence.Start > TimeSpan.Zero) && sharedReaders[i]?.FrameAt(shared!.ContentTime(i, time)) is { } next)
                    {
                        sharedFrames[i].Bitmap.Dispose();
                        sharedFrames[i] = sharedFrames[i] with { Bitmap = next };
                    }

                    sharedFrames[i] = sharedFrames[i] with { Time = time };
                }

                g.Clear(Color.White);
                job.Layers(segment.Frames, segment.OwnLayers);
                var layers = segment.OwnLayers;
                if (shared is not null && sequence.SharedShownOn[index])
                {
                    shared.Layers(sharedFrames, sharedLayers);
                    segment.OwnLayers.CopyTo(segment.AllLayers, 0);
                    sharedLayers.CopyTo(segment.AllLayers, segment.OwnLayers.Length);
                    layers = segment.AllLayers;
                }

                Compositor.Draw(g, job.Cells(segment.Frames), job.Layout, canvas, job.Borders, job.Seams, layers: layers, background: job.Background, backgroundImage: job.BackgroundImage(segment.Frames));
                encoder.WriteFrame(bitmap, at, Animation.FrameTime(k + 1) - at);
                if ((k + 1) % MemoryProbe.EveryFrames == 0)
                {
                    probe.Sample(k + 1, encoder);
                }

                progress?.Report((k + 1) / (double)count);
            }

            encoder.Finish();
            probe.Sample(count, encoder, "finished");
            finished = true;
            return encoder is VideoEncoder video
                ? new Result(canvas, sequence.Length, count, video.MixedSounds, video.FailedSounds, probe.PeakPrivateBytes) { UsedGpu = video.UsesGpu, Elapsed = clock.Elapsed }
                : new Result(canvas, sequence.Length, count, [], [], probe.PeakPrivateBytes) { Elapsed = clock.Elapsed };
        }
        finally
        {
            encoder?.Dispose();
            segment?.Dispose();
            for (int i = 0; i < sharedReaders.Length; i++)
            {
                sharedReaders[i]?.Dispose();
                if (shared!.Items[i].Source is not null)
                {
                    sharedFrames[i].Bitmap?.Dispose();
                }
            }

            if (!finished)
            {
                TryDelete(path);
            }
        }
    }

    /// <summary>
    /// The canvas of the whole sequence: the largest of the surfaces' native sizes — each from the pages its contents
    /// show, as a still sizes it —, the cap and the Custom format's exact pixels applied by each (§ Export).
    /// </summary>
    private static Size SequenceCanvas(Sequence sequence)
    {
        var largest = Size.Empty;
        foreach (var job in sequence.Surfaces)
        {
            var frames = new Frame[job.Items.Count];
            try
            {
                for (int i = 0; i < frames.Length; i++)
                {
                    frames[i] = FirstFrame(job.Items[i], play: false, out _);
                }

                var layers = new LayerFrame[job.LayerPlaces.Count];
                job.Layers(frames, layers);
                var size = CanvasSizer.For(job.Cells(frames), job.Layout, job.Ratio, job.Borders, job.VideoMaxSide, layers, job.BackgroundImage(frames), job.Exact);
                if ((long)size.Width * size.Height > (long)largest.Width * largest.Height)
                {
                    largest = size;
                }
            }
            finally
            {
                for (int i = 0; i < frames.Length; i++)
                {
                    if (job.Items[i].Source is not null)
                    {
                        frames[i].Bitmap?.Dispose();
                    }
                }
            }
        }

        return largest.IsEmpty ? CanvasSizer.For([], null, sequence.Ratio, null, sequence.VideoMaxSide, [], null, sequence.Exact) : largest;
    }

    /// <summary>One surface's span being written: its job, its readers and frames, its layers' frames.</summary>
    private sealed class Segment : IDisposable
    {
        private Segment(Job job, int index, TimeSpan origin, int sharedLayers)
        {
            this.Job = job;
            this.Index = index;
            this.Origin = origin;
            this.Readers = new AnimationReader?[job.Items.Count];
            this.Frames = new Frame[job.Items.Count];
            this.OwnLayers = new LayerFrame[job.LayerPlaces.Count];
            this.AllLayers = new LayerFrame[job.LayerPlaces.Count + sharedLayers];
        }

        public Job Job { get; }

        public int Index { get; }

        /// <summary>Where this play of the surface began on the grid's timeline.</summary>
        public TimeSpan Origin { get; }

        public AnimationReader?[] Readers { get; }

        public Frame[] Frames { get; }

        public LayerFrame[] OwnLayers { get; }

        public LayerFrame[] AllLayers { get; }

        /// <summary>Opens the readers of <paramref name="job"/>'s playing contents, each on its first frame.</summary>
        public static Segment Open(Job job, int index, TimeSpan origin, int sharedLayers)
        {
            var segment = new Segment(job, index, origin, sharedLayers);
            try
            {
                for (int i = 0; i < job.Items.Count; i++)
                {
                    segment.Frames[i] = FirstFrame(job.Items[i], play: true, out segment.Readers[i]);
                }

                return segment;
            }
            catch
            {
                segment.Dispose();
                throw;
            }
        }

        public void Dispose()
        {
            for (int i = 0; i < this.Readers.Length; i++)
            {
                this.Readers[i]?.Dispose();
                if (this.Job.Items[i].Source is not null)
                {
                    this.Frames[i].Bitmap?.Dispose();
                }
            }
        }
    }
}
