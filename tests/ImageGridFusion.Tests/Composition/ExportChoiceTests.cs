using ImageGridFusion.Composition;

namespace ImageGridFusion.Tests.Composition;

/// <summary>
/// The MP4 export's choices (workfiles/20261120-long-video-export-speed.md § Choices): the frame rate per level, the
/// encoder Auto resolves to, what each level asks of the encoder, and the frame rate's own arithmetic.
/// </summary>
[TestClass]
public sealed class ExportChoiceTests
{
    private static readonly PlayingContent Video25 = new(25, 1, false);

    [TestMethod]
    public void QualityKeepsThirtyFps()
    {
        Assert.AreEqual(FrameRate.Default, ExportChoice.FrameRateFor(ExportLevel.Quality, [Video25]));
    }

    [TestMethod]
    public void FasterLevelsFollowTheFastestVideo()
    {
        Assert.AreEqual(new FrameRate(25, 1), ExportChoice.FrameRateFor(ExportLevel.Balanced, [Video25]));
        Assert.AreEqual(new FrameRate(25, 1), ExportChoice.FrameRateFor(ExportLevel.Fast, [new(24, 1, false), Video25]));
        Assert.AreEqual(new FrameRate(29970, 1000), ExportChoice.FrameRateFor(ExportLevel.Fast, [new(29.97, 1, false)]));
    }

    [TestMethod]
    public void SpeedCountsAndThirtyFpsIsTheMost()
    {
        Assert.AreEqual(new FrameRate(12500, 1000), ExportChoice.FrameRateFor(ExportLevel.Balanced, [new(25, 0.5, false)]));
        Assert.AreEqual(FrameRate.Default, ExportChoice.FrameRateFor(ExportLevel.Balanced, [new(25, 2, false)]));
        Assert.AreEqual(FrameRate.Default, ExportChoice.FrameRateFor(ExportLevel.Balanced, [new(60, 1, false)]));
    }

    [TestMethod]
    public void ThirtyFpsWithoutAVideoRateOrWithAMotion()
    {
        Assert.AreEqual(FrameRate.Default, ExportChoice.FrameRateFor(ExportLevel.Fast, []));
        Assert.AreEqual(FrameRate.Default, ExportChoice.FrameRateFor(ExportLevel.Fast, [Video25, new(null, 1, false)]));
        Assert.AreEqual(FrameRate.Default, ExportChoice.FrameRateFor(ExportLevel.Fast, [Video25, new(null, 1, true)]));
        Assert.AreEqual(FrameRate.Default, ExportChoice.FrameRateFor(ExportLevel.Fast, [new(25, 1, true)]));
    }

    [TestMethod]
    public void AutoTakesTheGpuWhenThereIsOne()
    {
        Assert.IsTrue(new ExportChoice(VideoEncoderChoice.Auto, ExportLevel.Quality).UsesGpu(gpuAvailable: true));
        Assert.IsFalse(new ExportChoice(VideoEncoderChoice.Auto, ExportLevel.Quality).UsesGpu(gpuAvailable: false));
        Assert.IsFalse(new ExportChoice(VideoEncoderChoice.Cpu, ExportLevel.Quality).UsesGpu(gpuAvailable: true));
        Assert.IsTrue(new ExportChoice(VideoEncoderChoice.Gpu, ExportLevel.Quality).UsesGpu(gpuAvailable: false));
    }

    [TestMethod]
    public void QualityLeavesTheEncoderItsOwnBalance()
    {
        Assert.IsNull(new ExportChoice(VideoEncoderChoice.Cpu, ExportLevel.Quality).QualityVsSpeed);
        Assert.AreEqual(33, new ExportChoice(VideoEncoderChoice.Cpu, ExportLevel.Balanced).QualityVsSpeed);
        Assert.AreEqual(0, new ExportChoice(VideoEncoderChoice.Cpu, ExportLevel.Fast).QualityVsSpeed);
    }

    [TestMethod]
    public void DefaultRateGivesTheAppsFormerFrames()
    {
        foreach (int frame in new[] { 0, 1, 29, 30, 31, 1799 })
        {
            Assert.AreEqual(TimeSpan.FromTicks(frame * TimeSpan.TicksPerSecond / 30), FrameRate.Default.FrameTime(frame));
        }

        Assert.AreEqual(60, FrameRate.Default.FrameCount(TimeSpan.FromSeconds(2)));
        Assert.AreEqual(61, FrameRate.Default.FrameCount(TimeSpan.FromSeconds(2.01)));
    }

    [TestMethod]
    public void FractionalRateCountsItsFrames()
    {
        var rate = FrameRate.From(29.97);
        Assert.AreEqual(300, rate.FrameCount(TimeSpan.FromSeconds(10)));
        Assert.AreEqual(TimeSpan.FromTicks(1000 * TimeSpan.TicksPerSecond / 29970), rate.FrameTime(1));
    }
}
