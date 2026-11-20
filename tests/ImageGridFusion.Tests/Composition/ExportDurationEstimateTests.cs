using System.Drawing;
using ImageGridFusion.Composition;

namespace ImageGridFusion.Tests.Composition;

/// <summary>
/// The export's duration estimate (workfiles/20261120-long-video-export-speed.md § The Estimate): a throughput measured
/// once gives the duration of any canvas and frame count, the time left of an export running, and the throughputs as the
/// settings keep them; the MP4's size follows its frame rate.
/// </summary>
[TestClass]
public sealed class ExportDurationEstimateTests
{
    [TestMethod]
    public void ThroughputScalesWithTheCanvasAndTheFrames()
    {
        // 100 frames of 1000 × 500 in 10 s: 5 million pixels a second.
        double throughput = ExportDuration.Throughput(new Size(1000, 500), 100, TimeSpan.FromSeconds(10))!.Value;
        Assert.AreEqual(5_000_000, throughput, 1e-6);

        // Twice the pixels, three times the frames: six times as long.
        Assert.AreEqual(TimeSpan.FromSeconds(60), ExportDuration.Of(new Size(2000, 500), 300, throughput));
    }

    [TestMethod]
    public void NothingToMeasureGivesNothing()
    {
        Assert.IsNull(ExportDuration.Throughput(new Size(100, 100), 0, TimeSpan.FromSeconds(1)));
        Assert.IsNull(ExportDuration.Throughput(new Size(100, 100), 10, TimeSpan.Zero));
        Assert.IsNull(ExportDuration.Of(new Size(100, 100), 10, null));
    }

    [TestMethod]
    public void TimeLeftOnceItCanBeTold()
    {
        Assert.IsNull(ExportDuration.Left(TimeSpan.FromSeconds(10), 0.01));
        Assert.IsNull(ExportDuration.Left(TimeSpan.FromSeconds(1), 0.5));
        Assert.AreEqual(TimeSpan.FromSeconds(30), ExportDuration.Left(TimeSpan.FromSeconds(10), 0.25));
        Assert.AreEqual(TimeSpan.Zero, ExportDuration.Left(TimeSpan.FromSeconds(10), 1));
    }

    [TestMethod]
    public void KeysNameTheEncoderAndTheLevel()
    {
        Assert.AreEqual("gpu.balanced", ExportDuration.Key(true, ExportLevel.Balanced));
        Assert.AreEqual("cpu.quality", ExportDuration.Key(false, ExportLevel.Quality));
    }

    [TestMethod]
    public void ThroughputsRoundTripAndBadPartsAreLeftOut()
    {
        var kept = new Dictionary<string, double> { ["gpu.fast"] = 1.25e8, ["cpu.quality"] = 3.5e7 };
        CollectionAssert.AreEquivalent(kept, ExportDuration.Parse(ExportDuration.Format(kept)));

        var read = ExportDuration.Parse("cpu.quality=12;broken;gpu.fast=abc;cpu.fast=-3;=4");
        Assert.AreEqual(1, read.Count);
        Assert.AreEqual(12, read["cpu.quality"]);
        Assert.AreEqual(0, ExportDuration.Parse(null).Count);
    }

    [TestMethod]
    public void VideoSizeFollowsTheFrameRate()
    {
        var size = new Size(1920, 1080);
        Assert.AreEqual(OutputEstimate.VideoBitrate(size), OutputEstimate.VideoBitrate(size, 30));
        Assert.IsTrue(OutputEstimate.VideoBitrate(size, 25) < OutputEstimate.VideoBitrate(size, 30));
        Assert.IsTrue(OutputEstimate.Mp4UpperBound(size, TimeSpan.FromMinutes(1), true, 25) < OutputEstimate.Mp4UpperBound(size, TimeSpan.FromMinutes(1), true));
    }
}
