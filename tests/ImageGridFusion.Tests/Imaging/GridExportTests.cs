using System.Diagnostics;
using System.Drawing;
using System.Drawing.Imaging;
using ImageGridFusion.Composition;
using ImageGridFusion.Imaging;

namespace ImageGridFusion.Tests.Imaging;

/// <summary>
/// An MP4 export of one video with a Background and the Borders, on the pipeline, with each choice
/// (workfiles/20261120-long-video-export-speed.md): its frame rate per level, its encoder, the trial render, a
/// cancellation. A short video is written first by the app's own encoder, at 25 fps.
/// </summary>
[TestClass]
public sealed class GridExportTests
{
    private static readonly FrameRate SourceRate = new(25, 1);
    private static readonly TimeSpan SourceLength = TimeSpan.FromSeconds(2);

    private static string _folder = "";
    private static string _source = "";

    public TestContext TestContext { get; set; } = null!;

    [ClassInitialize]
    public static void WriteSource(TestContext _)
    {
        _folder = Path.Combine(Path.GetTempPath(), "image-grid-fusion-tests", $"export-{Guid.NewGuid():N}");
        Directory.CreateDirectory(_folder);
        _source = Path.Combine(_folder, "source.mp4");
        WriteVideo(_source, new Size(640, 360), SourceRate, SourceLength);
    }

    [ClassCleanup]
    public static void DeleteFolder()
    {
        try
        {
            Directory.Delete(_folder, recursive: true);
        }
        catch (IOException)
        {
            // Left in the temp folder.
        }
    }

    [TestMethod]
    public void QualityWritesThirtyFps()
    {
        var (result, written) = this.Export(new ExportChoice(VideoEncoderChoice.Cpu, ExportLevel.Quality), gpu: false);

        Assert.AreEqual(FrameRate.Default, result.Rate);
        Assert.AreEqual(FrameRate.Default.FrameCount(SourceLength), result.Frames);
        Assert.IsFalse(result.UsedGpu);
        Assert.AreEqual(30, written.FrameRate!.Value, 0.01);
        Assert.IsNotNull(result.Times);
        Assert.IsTrue(result.Elapsed > TimeSpan.Zero);
    }

    [TestMethod]
    public void BalancedAndFastFollowTheSourceRate()
    {
        foreach (var level in new[] { ExportLevel.Balanced, ExportLevel.Fast })
        {
            var (result, written) = this.Export(new ExportChoice(VideoEncoderChoice.Cpu, level), gpu: false);

            Assert.AreEqual(SourceRate, result.Rate, level.ToString());
            Assert.AreEqual(SourceRate.FrameCount(SourceLength), result.Frames, level.ToString());
            Assert.AreEqual(25, written.FrameRate!.Value, 0.01, level.ToString());
        }
    }

    [TestMethod]
    public void GpuWritesAPlayableVideoOrTheCpuTakesOver()
    {
        var (result, written) = this.Export(new ExportChoice(VideoEncoderChoice.Gpu, ExportLevel.Quality), gpu: true);

        Assert.AreEqual(FrameRate.Default.FrameCount(SourceLength), written.Count);
        this.TestContext.WriteLine($"GPU available: {HardwareEncoding.Available}, used: {result.UsedGpu}, failed: {result.GpuFailed}");
        if (!HardwareEncoding.Available)
        {
            Assert.IsFalse(result.UsedGpu);
        }
    }

    [TestMethod]
    public void VideoDecodedSmallerKeepsItsPictureToTheBottomRow()
    {
        var pages = VideoFrames.TryOpen(_source);
        Assert.IsNotNull(pages);
        using (pages)
        using (var reader = pages.OpenAnimation(0.5))
        using (var frame = reader.FrameAt(TimeSpan.Zero))
        {
            Assert.IsNotNull(frame);
            Assert.AreEqual(new Size(320, 180), frame.Size);

            // The source's frames are 360 rows, decoded padded to 368: the bottom row is still the picture's background.
            var expected = Color.FromArgb(20, 40, 90);
            foreach (int y in new[] { 0, frame.Height - 1 })
            {
                var pixel = frame.GetPixel(frame.Width / 2, y);
                Assert.IsTrue(Math.Abs(pixel.R - expected.R) + Math.Abs(pixel.G - expected.G) + Math.Abs(pixel.B - expected.B) < 30, $"Row {y}: {pixel}");
            }
        }
    }

    [TestMethod]
    public void ReducedExportDecodesSmallAndWritesEveryFrame()
    {
        using var image = Load();
        using var job = GridExport.Job.Capture([image], GridLayout.Default(1), OutputFormats.TwitterRatio, GridBorders.Initial(Color.Lime, rounded: false), videoMaxSide: 1280, exact: new Size(240, 126));
        string path = Path.Combine(_folder, $"reduced-{Guid.NewGuid():N}.mp4");

        var result = GridExport.RenderAnimation(job, GridExport.Format.Mp4, path, null, CancellationToken.None, choice: new ExportChoice(VideoEncoderChoice.Cpu, ExportLevel.Quality));

        Assert.AreEqual(new Size(240, 126), result.Size);
        Assert.AreEqual(FrameRate.Default.FrameCount(SourceLength), VideoFrames.TryOpen(path)!.Count);
    }

    [TestMethod]
    public void TrialRenderWritesItsFramesThenDeletesItsFile()
    {
        using var image = Load();
        using var job = Capture(image);
        string path = Path.Combine(_folder, $"trial-{Guid.NewGuid():N}.mp4");

        var result = GridExport.TrialRender(job, path, new ExportChoice(VideoEncoderChoice.Cpu, ExportLevel.Quality), gpu: false, frames: 12, CancellationToken.None);

        Assert.AreEqual(12, result.Frames);
        Assert.IsFalse(File.Exists(path));
        Assert.IsNotNull(ExportDuration.Throughput(result.Size, result.Frames, result.Elapsed));
    }

    [TestMethod]
    public void CancelledExportDeletesItsFile()
    {
        using var image = Load();
        using var job = Capture(image);
        string path = Path.Combine(_folder, $"cancelled-{Guid.NewGuid():N}.mp4");
        using var cancellation = new CancellationTokenSource();
        var progress = new SynchronousProgress(done =>
        {
            if (done > 0.2)
            {
                cancellation.Cancel();
            }
        });

        Assert.ThrowsExactly<OperationCanceledException>(() => GridExport.RenderAnimation(job, GridExport.Format.Mp4, path, progress, cancellation.Token));
        Assert.IsFalse(File.Exists(path));
    }

    /// <summary>Exports the source with <paramref name="choice"/> and opens the file written.</summary>
    private (GridExport.Result Result, VideoFrames Written) Export(ExportChoice choice, bool gpu)
    {
        using var image = Load();
        using var job = Capture(image);
        string path = Path.Combine(_folder, $"{choice.Encoder}-{choice.Level}-{Guid.NewGuid():N}.mp4");
        var clock = Stopwatch.StartNew();
        var result = GridExport.RenderAnimation(job, GridExport.Format.Mp4, path, null, CancellationToken.None, choice: choice, gpu: gpu);
        this.TestContext.WriteLine($"{choice}: {result.Frames} frames in {clock.Elapsed.TotalSeconds:0.00} s, {result.Size}"
            + $" — decode {result.Times!.Produce.TotalSeconds:0.00} s, compose {result.Times.Transform.TotalSeconds:0.00} s, encode {result.Times.Consume.TotalSeconds:0.00} s, wall {result.Times.Wall.TotalSeconds:0.00} s");
        var written = VideoFrames.TryOpen(path);
        Assert.IsNotNull(written, "The file written is a video");
        return (result, written);
    }

    private static SourceImage Load()
    {
        var image = ImageLoader.TryLoadFile(_source);
        Assert.IsNotNull(image);
        image.Look = ImageLook.None.WithBackground(BackgroundEffect.Default.WithMode(BackgroundFill.CornerPixel));
        return image;
    }

    private static GridExport.Job Capture(SourceImage image) =>
        GridExport.Job.Capture([image], GridLayout.Default(1), OutputFormats.TwitterRatio, GridBorders.Initial(Color.HotPink, rounded: false), videoMaxSide: 1280);

    /// <summary>A moving pattern of <paramref name="length"/> at <paramref name="rate"/>, written by the app's encoder.</summary>
    private static void WriteVideo(string path, Size size, FrameRate rate, TimeSpan length)
    {
        using var encoder = VideoEncoder.Create(path, size, length, [], encoding: new VideoEncoding(false, null, rate));
        using var frame = new Bitmap(size.Width, size.Height, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(frame);
        int count = rate.FrameCount(length);
        for (int k = 0; k < count; k++)
        {
            g.Clear(Color.FromArgb(20, 40 + k % 100, 90));
            g.FillEllipse(Brushes.Gold, k * 5 % size.Width, size.Height / 3, 80, 80);
            var at = rate.FrameTime(k);
            encoder.WriteFrame(frame, at, rate.FrameTime(k + 1) - at);
        }

        encoder.Finish();
    }

    /// <summary>Reports on the export's thread, so the test sees the progress as it goes.</summary>
    private sealed class SynchronousProgress(Action<double> report) : IProgress<double>
    {
        public void Report(double value) => report(value);
    }
}
